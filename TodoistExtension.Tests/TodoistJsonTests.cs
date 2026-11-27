using System;
using System.Text.Json;
using Xunit;

namespace TodoistExtension.Tests;

public class TodoistJsonTests
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("Test UTC-6", TimeSpan.FromHours(-6), "Test UTC-6", "Test UTC-6");
    private const string TaskJson = """
        {"id":"6abcXYZ","content":"Buy cable","description":"USB-C","project_id":"projectA","priority":4,
         "labels":["errand","work"],"due":{"date":"2026-11-26","string":"every day","is_recurring":true},
         "day_order":-1,"child_order":3}
        """;

    [Fact]
    public void ParseTaskPage_ReadsFieldsAndCursor()
    {
        var page = TodoistJson.ParseTaskPage("{\"results\":[" + TaskJson + "],\"next_cursor\":\"page2\"}", Zone);
        var task = Assert.Single(page.Tasks);
        Assert.Equal("6abcXYZ", task.Id);
        Assert.Equal("Buy cable", task.Content);
        Assert.Equal("USB-C", task.Description);
        Assert.Equal("projectA", task.ProjectId);
        Assert.Equal(4, task.ApiPriority);
        Assert.Equal(1, task.PriorityLevel);
        Assert.Equal(new[] { "errand", "work" }, task.Labels);
        Assert.Equal(new DateOnly(2026, 11, 26), task.Due!.Date);
        Assert.True(task.Due.IsRecurring);
        Assert.Equal(-1, task.DayOrder);
        Assert.Equal(3, task.ChildOrder);
        Assert.Equal("page2", page.NextCursor);
    }

    [Fact]
    public void ParseTaskPage_NullCursorOnLastPage() =>
        Assert.Null(TodoistJson.ParseTaskPage("{\"results\":[],\"next_cursor\":null}", Zone).NextCursor);

    [Fact]
    public void ParseTask_MissingDueAndDayOrder_UsesNullAndZero()
    {
        using var doc = JsonDocument.Parse("{\"id\":\"abc\",\"content\":\"task\"}");
        var task = TodoistJson.ParseTask(doc.RootElement, Zone);
        Assert.Null(task.Due);
        Assert.Equal(0, task.DayOrder);
    }

    [Theory]
    [InlineData("123", "123")]
    [InlineData("\"6abcXYZ\"", "6abcXYZ")]
    public void ParseTask_NumericOrStringId_BothBecomeString(string jsonId, string expected)
    {
        using var doc = JsonDocument.Parse("{\"id\":" + jsonId + "}");
        Assert.Equal(expected, TodoistJson.ParseTask(doc.RootElement, Zone).Id);
    }

    [Fact]
    public void QuickAddBody_EscapesQuotesAndEmoji()
    {
        const string text = "say \"hi\" 🎉 #Obra p1";
        using var doc = JsonDocument.Parse(TodoistJson.QuickAddBody(text));
        Assert.Equal(text, doc.RootElement.GetProperty("text").GetString());
    }

    private static TodoistDue Due(string date)
    {
        using var doc = JsonDocument.Parse("{\"date\":\"" + date + "\",\"string\":\"27 nov 10:00 AM\",\"is_recurring\":false}");
        return TodoistJson.ParseDue(doc.RootElement, Zone);
    }

    [Fact]
    public void ParseDue_AllDay()
    {
        var due = Due("2026-11-26");
        Assert.Equal(new DateOnly(2026, 11, 26), due.Date);
        Assert.Null(due.DateTime);
        Assert.Equal("27 nov 10:00 AM", due.Text);
    }

    [Fact]
    public void ParseDue_UtcZ_ConvertsToLocalDate()
    {
        var due = Due("2026-11-27T16:00:00Z");
        Assert.Equal(new DateOnly(2026, 11, 27), due.Date);
        Assert.Equal(new DateTimeOffset(2026, 11, 27, 10, 0, 0, TimeSpan.FromHours(-6)), due.DateTime);
        Assert.Equal(TimeSpan.FromHours(-6), due.DateTime!.Value.Offset);
    }

    [Fact]
    public void ParseDue_UtcZ_CrossesMidnight()
    {
        var due = Due("2026-11-27T03:00:00Z");
        Assert.Equal(new DateOnly(2026, 11, 26), due.Date);
        Assert.Equal(21, due.DateTime!.Value.Hour);
    }

    [Fact]
    public void ParseDue_Floating()
    {
        var due = Due("2026-11-27T10:00:00");
        Assert.Equal(new DateOnly(2026, 11, 27), due.Date);
        Assert.Equal(10, due.DateTime!.Value.Hour);
        Assert.Equal(TimeSpan.FromHours(-6), due.DateTime.Value.Offset);
    }

    [Fact]
    public void ParseProjectPage_ReadsAlphanumericIdsAndCursor()
    {
        var page = TodoistJson.ParseProjectPage("""{"results":[{"id":"projAb9","name":"Work","color":"blue"}],"next_cursor":"next"}""");
        Assert.Equal(new TodoistProject("projAb9", "Work", Color: "blue"), Assert.Single(page.Projects));
        Assert.Equal("next", page.NextCursor);
    }

    [Fact]
    public void ParseProjectPage_InboxProject_TrueAndDefaultFalse()
    {
        var page = TodoistJson.ParseProjectPage("""{"results":[{"id":"in","name":"Inbox","inbox_project":true},{"id":"work","name":"Work"},{"id":"other","name":"Other","inbox_project":false}],"next_cursor":null}""");
        Assert.True(page.Projects[0].IsInbox);
        Assert.False(page.Projects[1].IsInbox);
        Assert.False(page.Projects[2].IsInbox);
    }
}
