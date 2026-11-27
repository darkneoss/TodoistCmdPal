using Xunit;

namespace TodoistExtension.Tests;

public class BandViewTests
{
    [Fact]
    public void Project_SubtitleAndEmpty()
    {
        var task = TaskSorterTests.Make("Next");
        Assert.Equal(("Next", "Inbox · 1 task", true), BandView.For(StoreStatus.Ready, task, 2, 3, "Inbox", 1));
        Assert.Equal(("Next", "Work · 2 tasks", true), BandView.For(StoreStatus.Ready, task, 2, 3, "Work", 2));
        Assert.Equal(("No tasks in Work", "Work · 0 tasks", false), BandView.For(StoreStatus.Ready, null, 0, 0, "Work", 0));
    }

    [Fact]
    public void Ready_ShowsPinnedContentAndCounts()
    {
        var next = TaskSorterTests.Make("Pinned project task") with { Due = null };
        Assert.Equal((next.Content, "2 overdue · 3 today", true), BandView.For(StoreStatus.Ready, next, 2, 3));
    }

    [Fact]
    public void Ready_NoOverdue_SubtitleOnlyToday() =>
        Assert.Equal(("Next task", "3 today", true),
            BandView.For(StoreStatus.Ready, TaskSorterTests.Make("Next task"), 0, 3));

    [Fact]
    public void Empty_AllDone_NoComplete() =>
        Assert.Equal(("All done for today", "", false), BandView.For(StoreStatus.Ready, null, 0, 0));

    [Theory]
    [InlineData(StoreStatus.NoToken, "Set Todoist token")]
    [InlineData(StoreStatus.Unauthorized, "Invalid Todoist token")]
    public void NoToken_SetTokenText(StoreStatus status, string title) =>
        Assert.Equal((title, "", false), BandView.For(status, TaskSorterTests.Make("cached"), 2, 3));

    [Fact]
    public void Error_OfflineText() =>
        Assert.Equal(("Todoist: offline", "", false),
            BandView.For(StoreStatus.Error, TaskSorterTests.Make("cached"), 2, 3));

    [Fact]
    public void Loading_NoTask_ShowsLoading() =>
        Assert.Equal(("Todoist", "Loading…", false), BandView.For(StoreStatus.Loading, null, 0, 0));
}
