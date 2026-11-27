using System;
using Xunit;

namespace TodoistExtension.Tests;

public class TaskTextTests
{
    [Fact]
    public void Subtitle_TimedOverdue_UsesDateWithoutRepeatingTags()
    {
        var task = TaskSorterTests.Make("abc", hour: 8, date: new DateOnly(2026, 11, 25));
        task = task with { Due = task.Due! with { Text = "ayer" } };
        Assert.Equal("Work · Wed 25 Nov", TaskText.Subtitle(task, "Work", new DateOnly(2026, 11, 26)));
    }

    [Fact]
    public void Subtitle_DueTextWithTime_DoesNotRepeatTime()
    {
        var task = TaskSorterTests.Make("abc", hour: 10, date: new DateOnly(2026, 11, 27));
        task = task with { Due = task.Due! with { Text = "27 nov 10:00 AM" } };
        Assert.Equal("Work · Fri 27 Nov", TaskText.Subtitle(task, "Work", new DateOnly(2026, 11, 26)));
    }

    [Fact]
    public void Subtitle_MissingProjectAndDue_HasNoSeparators() =>
        Assert.Equal("", TaskText.Subtitle(TaskSorterTests.Make("abc") with { Due = null }, null, new DateOnly(2026, 11, 26)));

    [Fact]
    public void Urls_UseVerifiedRoutesAndEscapeIds()
    {
        Assert.Equal("https://app.todoist.com/app/task/6abcXYZ", TaskText.WebUrl("6abcXYZ"));
        Assert.Equal("todoist://task?id=a%26b", TaskText.AppUrl("a&b"));
    }
}
