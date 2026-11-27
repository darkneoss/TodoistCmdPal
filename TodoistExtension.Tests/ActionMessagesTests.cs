using Xunit;

namespace TodoistExtension.Tests;

public class ActionMessagesTests
{
    [Fact]
    public void Added_UsesContent() =>
        Assert.Equal("Added: Buy cable 🎉", ActionMessages.Added(TaskSorterTests.Make("id") with { Content = "Buy cable 🎉" }));

    [Fact]
    public void Failed_UsesErrorOrFallback()
    {
        Assert.Equal("Failed: offline", ActionMessages.Failed("offline"));
        Assert.Equal("Failed: Task could not be updated.", ActionMessages.Failed(null));
        Assert.Equal("Failed: Task could not be updated.", ActionMessages.Failed("  "));
        Assert.Equal("Failed: Task could not be added.", ActionMessages.Failed(null, "Task could not be added."));
    }

    [Fact]
    public void Postponed_TomorrowAndNextWeek()
    {
        Assert.Equal("Rescheduled to today", ActionMessages.Postponed(PostponeTarget.Today));
        Assert.Equal("Postponed to this weekend", ActionMessages.Postponed(PostponeTarget.ThisWeekend));
        Assert.Equal("Postponed to tomorrow", ActionMessages.Postponed(PostponeTarget.Tomorrow));
        Assert.Equal("Postponed to next week", ActionMessages.Postponed(PostponeTarget.NextWeek));
    }
}
