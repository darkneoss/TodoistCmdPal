using System.Linq;
using Xunit;

namespace TodoistExtension.Tests;

public class TodayViewTests
{
    [Fact]
    public void Filter_MatchesContentAndLabelsCaseInsensitive()
    {
        TodoistTask[] tasks =
        [
            TaskSorterTests.Make("1") with { Content = "Buy CABLE", Labels = ["work"] },
            TaskSorterTests.Make("2") with { Content = "Read", Labels = ["CableShop"] },
            TaskSorterTests.Make("3") with { Content = "Sleep", Labels = [] },
        ];
        var result = TodayView.Build(StoreStatus.Ready, null, tasks, "cAbLe");
        Assert.Null(result.State);
        Assert.Equal(new[] { "1", "2" }, result.Tasks.Select(t => t.Id));
        Assert.Equal(tasks, TodayView.Build(StoreStatus.Ready, null, tasks, "").Tasks);
        Assert.Equal("No matching tasks", TodayView.Build(StoreStatus.Ready, null, tasks, "missing").State?.Title);
    }

    [Theory]
    [InlineData(StoreStatus.NoToken, "settings", "Set your Todoist API token")]
    [InlineData(StoreStatus.Unauthorized, "settings", "Invalid API token")]
    [InlineData(StoreStatus.Loading, "loading", "Loading Todoist…")]
    [InlineData(StoreStatus.Ready, "empty", "All done for today 🎉")]
    [InlineData(StoreStatus.Error, "retry", "Couldn't reach Todoist")]
    public void StateItem_ForEachStatus(StoreStatus status, string kind, string title)
    {
        var result = TodayView.Build(status, "offline", [], "");
        Assert.Equal(kind, result.State?.Kind);
        Assert.Equal(title, result.State?.Title);
        Assert.Empty(result.Tasks);
        if (status == StoreStatus.Error) Assert.Equal("offline", result.State?.Subtitle);
    }

    [Theory]
    [InlineData(StoreStatus.NoToken)]
    [InlineData(StoreStatus.Unauthorized)]
    public void StateItem_SettingsHidesCachedTasks(StoreStatus status)
    {
        var result = TodayView.Build(status, null, [TaskSorterTests.Make("cached")], "");
        Assert.Equal("settings", result.State?.Kind);
        Assert.Empty(result.Tasks);
    }

    [Fact]
    public void Commands_RecurringWithoutPostpone_OmitsPostpone()
    {
        var recurring = TodayView.Commands(TaskSorterTests.Make("repeat", recurring: true), new System.DateOnly(2026, 11, 26));
        Assert.Equal(new[] { "Complete", "Show in Dock", "Open in browser" }, recurring);
        var normal = TodayView.Commands(TaskSorterTests.Make("once"), new System.DateOnly(2026, 11, 26));
        Assert.Contains("Tomorrow · Fri", normal);
        Assert.Contains("Next week · Mon 30 Nov", normal);
    }

    [Fact]
    public void StateItem_ErrorWithTasks_ShowsBannerAndKeepsTasks()
    {
        TodoistTask[] tasks = [TaskSorterTests.Make("cached")];
        var result = TodayView.Build(StoreStatus.Error, "Request timed out", tasks, "");
        Assert.Equal("retry", result.State?.Kind);
        Assert.Equal("Couldn't reach Todoist", result.State?.Title);
        Assert.Equal("Request timed out", result.State?.Subtitle);
        Assert.Equal(tasks, result.Tasks);
    }
}
