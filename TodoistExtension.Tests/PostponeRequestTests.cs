using System;
using System.Text.Json;
using Xunit;

namespace TodoistExtension.Tests;

public class PostponeRequestTests
{
    private static readonly DateOnly Today = new(2026, 11, 26);
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("UTC-6", TimeSpan.FromHours(-6), "UTC-6", "UTC-6");

    [Fact]
    public void TargetDate_AllTargets_FromThursdayAndSaturday()
    {
        Assert.Equal(Today, PostponeRequest.TargetDate(PostponeTarget.Today, Today));
        Assert.Equal(Today.AddDays(1), PostponeRequest.TargetDate(PostponeTarget.Tomorrow, Today));
        Assert.Equal(Today.AddDays(2), PostponeRequest.TargetDate(PostponeTarget.ThisWeekend, Today));
        Assert.Equal(Today.AddDays(4), PostponeRequest.TargetDate(PostponeTarget.NextWeek, Today));
        var saturday = Today.AddDays(2);
        Assert.Equal(saturday, PostponeRequest.TargetDate(PostponeTarget.Today, saturday));
        Assert.Equal(saturday.AddDays(1), PostponeRequest.TargetDate(PostponeTarget.Tomorrow, saturday));
        Assert.Equal(saturday.AddDays(7), PostponeRequest.TargetDate(PostponeTarget.ThisWeekend, saturday));
        Assert.Equal(saturday.AddDays(2), PostponeRequest.TargetDate(PostponeTarget.NextWeek, saturday));
        Assert.Equal(saturday.AddDays(7), PostponeRequest.TargetDate(PostponeTarget.ThisWeekend, saturday.AddDays(1)));
        var monday = Today.AddDays(4);
        Assert.Equal(monday.AddDays(7), PostponeRequest.TargetDate(PostponeTarget.NextWeek, monday));
    }

    [Fact]
    public void Body_AllDay_UsesDueDate()
    {
        using var doc = JsonDocument.Parse(PostponeRequest.Body(TaskSorterTests.Make("a"), PostponeTarget.Tomorrow, Today, Zone)!);
        Assert.Equal("2026-11-27", doc.RootElement.GetProperty("due_date").GetString());
        Assert.False(doc.RootElement.TryGetProperty("due_string", out _));
        Assert.False(doc.RootElement.TryGetProperty("due_datetime", out _));
    }

    [Fact]
    public void Body_Timed_KeepsLocalTime_ConvertsToUtc()
    {
        using var doc = JsonDocument.Parse(PostponeRequest.Body(TaskSorterTests.Make("a", hour: 10), PostponeTarget.NextWeek, Today, Zone)!);
        Assert.Equal("2026-11-30T16:00:00Z", doc.RootElement.GetProperty("due_datetime").GetString());
        Assert.False(doc.RootElement.TryGetProperty("due_date", out _));
    }

    [Fact]
    public void Offer_SameDate_False()
    {
        Assert.False(PostponeRequest.Offer(TaskSorterTests.Make("a"), PostponeTarget.Today, Today));
        Assert.True(PostponeRequest.Offer(TaskSorterTests.Make("a"), PostponeTarget.Tomorrow, Today));
        Assert.True(PostponeRequest.Offer(TaskSorterTests.Make("a") with { Due = null }, PostponeTarget.Today, Today));
    }

    [Fact]
    public void Labels_IncludeWeekday()
    {
        Assert.Equal("Today · Thu", PostponeRequest.Label(PostponeTarget.Today, Today));
        Assert.Equal("Tomorrow · Fri", PostponeRequest.Label(PostponeTarget.Tomorrow, Today));
        Assert.Equal("This weekend · Sat", PostponeRequest.Label(PostponeTarget.ThisWeekend, Today));
        Assert.Equal("Next week · Mon 30 Nov", PostponeRequest.Label(PostponeTarget.NextWeek, Today));
    }

    [Fact]
    public void Recurring_AllTargets_ReturnNullAndAreNotOffered()
    {
        var task = TaskSorterTests.Make("a", recurring: true);
        foreach (var target in Enum.GetValues<PostponeTarget>())
        {
            Assert.Null(PostponeRequest.Body(task, target, Today, Zone));
            Assert.False(PostponeRequest.Offer(task, target, Today));
        }
    }

    [Fact]
    public void Body_DstGap_AdvancesByZoneGap()
    {
        var start = TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 2, 0, 0), 3, 2, DayOfWeek.Sunday);
        var end = TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 2, 0, 0), 11, 1, DayOfWeek.Sunday);
        var rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(new DateTime(2026, 1, 1), new DateTime(2026, 12, 31), TimeSpan.FromHours(1), start, end);
        var zone = TimeZoneInfo.CreateCustomTimeZone("DST test", TimeSpan.FromHours(-6), "DST", "Standard", "Daylight", new[] { rule });
        var task = TaskSorterTests.Make("a") with { Due = new TodoistDue(new DateOnly(2026, 3, 7), new DateTimeOffset(2026, 3, 7, 2, 30, 0, TimeSpan.FromHours(-6)), "", false) };
        using var doc = JsonDocument.Parse(PostponeRequest.Body(task, PostponeTarget.Tomorrow, new DateOnly(2026, 3, 7), zone)!);
        Assert.Equal("2026-03-08T08:30:00Z", doc.RootElement.GetProperty("due_datetime").GetString());
    }
}
