using System;
using System.Linq;
using Xunit;

namespace TodoistExtension.Tests;

public class TaskSorterTests
{
    private static readonly DateOnly Today = new(2026, 11, 26);
    internal static TodoistTask Make(string id, int priority = 1, int? hour = null, DateOnly? date = null,
        int dayOrder = -1, string project = "a", int child = 0, bool recurring = false) =>
        new(id, id, "", project, priority, [], new TodoistDue(date ?? Today,
            hour is { } h ? new DateTimeOffset((date ?? Today).ToDateTime(new TimeOnly(h, 0)), TimeSpan.FromHours(-6)) : null,
            "today", recurring), dayOrder, child);

    [Fact]
    public void IsOverdue_YesterdayTrue_TodayWithPastTimeFalse()
    {
        Assert.True(TaskSorter.IsOverdue(Make("old", date: Today.AddDays(-1)), Today));
        Assert.False(TaskSorter.IsOverdue(Make("today", hour: 8), Today));
        Assert.False(TaskSorter.IsOverdue(Make("none") with { Due = null }, Today));
    }

    [Theory]
    [InlineData(SortOrder.TodoistOrder)]
    [InlineData(SortOrder.Priority)]
    [InlineData(SortOrder.Time)]
    public void Sort_OverdueAlwaysFirst_AllModes(SortOrder order)
    {
        var sorted = TaskSorter.Sort([Make("today", 4, 8, dayOrder: 0), Make("overdue", date: Today.AddDays(-1))], order, Today, ["a"]);
        Assert.Equal(new[] { "overdue", "today" }, sorted.Select(t => t.Id));
    }

    [Fact]
    public void Sort_TodoistOrder_DayOrderFirstThenMinusOneByProjectThenChildOrder()
    {
        var tasks = new[] { Make("unknown", project: "z"), Make("a2", child: 2), Make("b", project: "b"),
            Make("manual2", dayOrder: 2), Make("a1", child: 1), Make("manual0", dayOrder: 0) };
        Assert.Equal(new[] { "manual0", "manual2", "b", "a1", "a2", "unknown" },
            TaskSorter.Sort(tasks, SortOrder.TodoistOrder, Today, ["b", "a"]).Select(t => t.Id));
    }

    [Fact]
    public void Sort_Priority_P1BeforeP4_ThenTimedBeforeAllDay()
    {
        var tasks = new[] { Make("p4", 1, 8), Make("p1all", 4), Make("p1late", 4, 12), Make("p1early", 4, 9) };
        Assert.Equal(new[] { "p1early", "p1late", "p1all", "p4" },
            TaskSorter.Sort(tasks, SortOrder.Priority, Today, []).Select(t => t.Id));
    }

    [Fact]
    public void Sort_Time_AscendingAllDayLast_ThenPriority()
    {
        var tasks = new[] { Make("allP4"), Make("late", 4, 12), Make("earlyP4", 1, 8), Make("earlyP1", 4, 8), Make("allP1", 4) };
        Assert.Equal(new[] { "earlyP1", "earlyP4", "late", "allP1", "allP4" },
            TaskSorter.Sort(tasks, SortOrder.Time, Today, []).Select(t => t.Id));
    }

    [Fact]
    public void Sort_Time_OrdersOverdueDatesBeforeTimeOfDay()
    {
        var tasks = new[] { Make("yesterdayMorning", hour: 8, date: Today.AddDays(-1)),
            Make("olderAllDay", date: Today.AddDays(-2)) };
        Assert.Equal(new[] { "olderAllDay", "yesterdayMorning" },
            TaskSorter.Sort(tasks, SortOrder.Time, Today, []).Select(t => t.Id));
    }

    [Fact]
    public void Sort_Priority_TiesUseTodoistOrder()
    {
        Assert.Equal(new[] { "manual", "project" }, TaskSorter.Sort(
            [Make("project"), Make("manual", dayOrder: 0)], SortOrder.Priority, Today, ["a"]).Select(t => t.Id));
    }
}
