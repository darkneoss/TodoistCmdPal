using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace TodoistExtension.Tests;

public class TaskStoreTests
{
    private static FakeTimeProvider Clock() => new(new DateTimeOffset(2026, 11, 26, 12, 0, 0, TimeSpan.Zero));
    private static TaskStore Store(FakeTodoistApi api, FakeTimeProvider? time = null, Func<string>? token = null,
        Func<SortOrder>? sort = null, TimeZoneInfo? zone = null) =>
        new(api, token ?? (() => "test-token"), sort ?? (() => SortOrder.TodoistOrder), time ?? Clock(), zone ?? TimeZoneInfo.Utc);
    private static TaskCompletionSource<T> Signal<T>() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    [Fact]
    public async Task Complete_TaskNotInToday_CallsApiAndInvalidatesProjectCache()
    {
        var task = TaskSorterTests.Make("project-only", project: "b");
        var api = new FakeTodoistApi { ProjectTasks = new[] { task } };
        using var store = Store(api);
        await store.RefreshAsync();
        Assert.Single(await store.GetProjectTasksAsync("b"));
        Assert.True(await store.CompleteAsync(task));
        await store.WhenIdle();
        Assert.Equal(1, api.Closes);
        Assert.Equal(2, api.Reads);
        Assert.Empty(store.Tasks);
        Assert.Empty(await store.GetProjectTasksAsync("b"));
        Assert.Equal(2, api.ProjectTaskReads);
    }

    [Fact]
    public async Task ProjectTasks_CachedFor60s()
    {
        var time = Clock();
        var api = new FakeTodoistApi { ProjectTasks = new[] { TaskSorterTests.Make("a") } };
        using var store = Store(api, time);
        Assert.Single(await store.GetProjectTasksAsync("a"));
        time.Advance(TimeSpan.FromSeconds(59));
        Assert.Single(await store.GetProjectTasksAsync("a"));
        Assert.Equal(1, api.ProjectTaskReads);
        Assert.Empty(await store.GetProjectTasksAsync("b"));
        Assert.Equal(2, api.ProjectTaskReads);
        time.Advance(TimeSpan.FromSeconds(1));
        await store.GetProjectTasksAsync("a");
        Assert.Equal(3, api.ProjectTaskReads);
    }

    [Fact]
    public async Task ProjectTasks_ApiError_Throws()
    {
        var api = new FakeTodoistApi { ProjectTaskError = new InvalidOperationException("offline") };
        using var store = Store(api);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => store.GetProjectTasksAsync("a"));
        Assert.Equal("offline", error.Message);
        api.ProjectTaskError = null;
        Assert.Empty(await store.GetProjectTasksAsync("a"));
        Assert.Equal(2, api.ProjectTaskReads);
    }

    [Fact]
    public async Task ProjectTasks_ChildOrderWithoutOverdueFirst()
    {
        var api = new FakeTodoistApi { ProjectTasks = new[]
        {
            TaskSorterTests.Make("overdue", date: new DateOnly(2026, 11, 25), child: 2),
            TaskSorterTests.Make("undated", child: 1) with { Due = null },
        } };
        using var store = Store(api);
        Assert.Equal(new[] { "undated", "overdue" }, (await store.GetProjectTasksAsync("a")).Select(t => t.Id));
    }

    [Fact]
    public async Task Postpone_TaskNotInToday_CallsApiAndInvalidatesOnlyItsProject()
    {
        var task = TaskSorterTests.Make("project-only");
        var api = new FakeTodoistApi { ProjectTasks = new[] { task } };
        using var store = Store(api);
        await store.GetProjectTasksAsync("a");
        await store.GetProjectTasksAsync("b");
        Assert.True(await store.PostponeAsync(task, PostponeTarget.NextWeek));
        await store.WhenIdle();
        Assert.Equal(1, api.Postpones);
        Assert.Empty(store.Tasks);
        await store.GetProjectTasksAsync("b");
        Assert.Equal(2, api.ProjectTaskReads);
        Assert.Single(await store.GetProjectTasksAsync("a"));
        Assert.Equal(3, api.ProjectTaskReads);
    }

    [Fact]
    public async Task Complete_ProjectTaskFailure_DoesNotInsertIntoToday()
    {
        var api = new FakeTodoistApi { ActionError = new InvalidOperationException("offline") };
        using var store = Store(api);
        Assert.False(await store.CompleteAsync(TaskSorterTests.Make("outside")));
        Assert.Empty(store.Tasks);
        Assert.Equal("offline", store.ErrorMessage);
    }

    [Fact]
    public async Task Projects_ReusesTodayCacheUnlessForced()
    {
        var api = new FakeTodoistApi { Projects = new[] { new TodoistProject("a", "Work"), new TodoistProject("in", "Localized", true) } };
        using var store = Store(api);
        await store.RefreshAsync();
        Assert.Equal("in", (await store.GetProjectsAsync())[0].Id);
        Assert.Equal(1, api.ProjectReads);
        await store.GetProjectsAsync(true);
        Assert.Equal(2, api.ProjectReads);
    }

    [Fact]
    public async Task ProjectTasks_ConcurrentCallsShareCache()
    {
        var release = Signal<IReadOnlyList<TodoistTask>>();
        var api = new FakeTodoistApi { ReadProjectTasks = _ => release.Task };
        using var store = Store(api);
        var first = store.GetProjectTasksAsync("a");
        var second = store.GetProjectTasksAsync("a");
        Assert.Equal(1, api.ProjectTaskReads);
        release.SetResult(new[] { TaskSorterTests.Make("a") });
        await Task.WhenAll(first, second);
        Assert.Equal(1, api.ProjectTaskReads);
    }

    [Fact]
    public async Task ProjectTasks_InFlightReadAfterComplete_DoesNotPublishStaleTask()
    {
        var release = Signal<IReadOnlyList<TodoistTask>>();
        var task = TaskSorterTests.Make("outside");
        var api = new FakeTodoistApi { ReadProjectTasks = _ => release.Task };
        using var store = Store(api);
        var read = store.GetProjectTasksAsync("a");
        Assert.True(await store.CompleteAsync(task));
        await store.WhenIdle();
        api.ReadProjectTasks = null;
        release.SetResult(new[] { task });
        Assert.Empty(await read);
        Assert.Empty(await store.GetProjectTasksAsync("a"));
        Assert.Equal(2, api.ProjectTaskReads);
    }

    [Fact]
    public async Task ProjectReads_NoToken_ThrowWithoutCallingApi()
    {
        var api = new FakeTodoistApi();
        using var store = Store(api, token: () => "");
        await Assert.ThrowsAsync<TodoistUnauthorizedException>(() => store.GetProjectsAsync());
        await Assert.ThrowsAsync<TodoistUnauthorizedException>(() => store.GetProjectTasksAsync("a"));
        Assert.Equal(0, api.ProjectReads);
        Assert.Equal(0, api.ProjectTaskReads);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\r\n")]
    public async Task Refresh_NoToken_StatusNoTokenAndNoApiCall(string token)
    {
        var api = new FakeTodoistApi();
        using var store = Store(api, token: () => token);
        await store.RefreshAsync();
        Assert.Equal(StoreStatus.NoToken, store.Status);
        Assert.Equal(0, api.Reads);
        Assert.Equal(0, api.ProjectReads);
    }

    [Fact]
    public async Task Refresh_401_StatusUnauthorized()
    {
        var api = new FakeTodoistApi { ReadError = new TodoistUnauthorizedException() };
        using var store = Store(api);
        await store.RefreshAsync();
        Assert.Equal(StoreStatus.Unauthorized, store.Status);
    }

    [Fact]
    public async Task Refresh_NetworkError_StatusErrorKeepsPreviousTasks()
    {
        var api = new FakeTodoistApi { Tasks = [TaskSorterTests.Make("a")] };
        using var store = Store(api);
        await store.RefreshAsync();
        api.ReadError = new InvalidOperationException("offline");
        await store.RefreshAsync(true);
        Assert.Equal(StoreStatus.Error, store.Status);
        Assert.Equal("offline", store.ErrorMessage);
        Assert.Equal("a", Assert.Single(store.Tasks).Id);
    }

    [Fact]
    public async Task Refresh_Within60s_SkipsUnlessForced()
    {
        var time = Clock();
        var api = new FakeTodoistApi();
        using var store = Store(api, time);
        await store.RefreshAsync();
        time.Advance(TimeSpan.FromSeconds(59));
        await store.RefreshAsync();
        Assert.Equal(1, api.Reads);
        await store.RefreshAsync(true);
        Assert.Equal(2, api.Reads);
        time.Advance(TimeSpan.FromSeconds(60));
        await store.RefreshAsync();
        Assert.Equal(3, api.Reads);
    }

    [Fact]
    public async Task Refresh_FailedAttempt_DedupsNonForcedWithin60s()
    {
        var time = Clock();
        var api = new FakeTodoistApi { ReadError = new InvalidOperationException("offline") };
        using var store = Store(api, time);
        await store.RefreshAsync();
        await store.RefreshAsync();
        await store.RefreshAsync();
        Assert.Equal(1, api.Reads);
        Assert.Equal(StoreStatus.Error, store.Status);
        time.Advance(TimeSpan.FromSeconds(60));
        await store.RefreshAsync();
        Assert.Equal(2, api.Reads);
    }

    [Fact]
    public async Task Refresh_NoToken_RepeatedCallsDoNotNotifyEachTime()
    {
        var api = new FakeTodoistApi();
        using var store = Store(api, token: () => "");
        var changes = 0;
        store.Changed += (_, _) => changes++;
        await store.RefreshAsync(true);
        await store.RefreshAsync(true);
        await store.RefreshAsync(true);
        Assert.Equal(StoreStatus.NoToken, store.Status);
        Assert.True(changes <= 1, $"Changed fired {changes} times");
        Assert.Equal(0, api.Reads);
    }

    [Fact]
    public async Task Complete_RemovesImmediately_RaisesChanged()
    {
        var close = Signal<bool>();
        var api = new FakeTodoistApi { Tasks = [TaskSorterTests.Make("a")], Close = _ => close.Task };
        using var store = Store(api);
        await store.RefreshAsync();
        var changes = 0;
        store.Changed += (_, _) => changes++;
        var completion = store.CompleteAsync("a");
        Assert.Empty(store.Tasks);
        Assert.Equal(1, changes);
        Assert.False(completion.IsCompleted);
        close.SetResult(true);
        Assert.True(await completion);
        await store.WhenIdle();
        Assert.Empty(store.Tasks);
    }

    [Fact]
    public async Task Complete_ApiFails_RestoresTaskReturnsFalse()
    {
        var tasks = new[] { TaskSorterTests.Make("a"), TaskSorterTests.Make("b"), TaskSorterTests.Make("c") };
        var api = new FakeTodoistApi { Tasks = tasks, ActionError = new InvalidOperationException("offline") };
        using var store = Store(api);
        await store.RefreshAsync();
        var changes = 0;
        store.Changed += (_, _) => changes++;
        Assert.False(await store.CompleteAsync("b"));
        Assert.Equal(tasks, store.Tasks);
        Assert.Equal(2, changes);
        Assert.Equal("offline", store.ErrorMessage);
    }

    [Fact]
    public async Task Complete_DuringInFlightRefresh_TaskDoesNotReappear()
    {
        var task = TaskSorterTests.Make("a");
        var api = new FakeTodoistApi { Tasks = [task] };
        using var store = Store(api);
        await store.RefreshAsync();
        var entered = Signal<bool>();
        var release = Signal<IReadOnlyList<TodoistTask>>();
        api.Read = _ => { entered.TrySetResult(true); return release.Task; };
        var refresh = store.RefreshAsync(true);
        await entered.Task;
        Assert.True(await store.CompleteAsync("a"));
        api.Read = null;
        release.SetResult([task]);
        await refresh;
        await store.WhenIdle();
        Assert.Empty(store.Tasks);
        Assert.Equal(3, api.Reads);
    }

    [Fact]
    public async Task Refresh_EpochChanged_RetriesWithoutPublishingStaleResult()
    {
        var close = Signal<bool>();
        var api = new FakeTodoistApi { Tasks = [TaskSorterTests.Make("a")], Close = _ => close.Task };
        using var store = Store(api);
        await store.RefreshAsync();
        var entered = Signal<bool>();
        var release = Signal<IReadOnlyList<TodoistTask>>();
        api.Read = _ => { entered.SetResult(true); return release.Task; };
        var refresh = store.RefreshAsync(true);
        await entered.Task;
        var completion = store.CompleteAsync("a");
        api.Read = null;
        release.SetResult([TaskSorterTests.Make("stale")]);
        await refresh;
        Assert.Equal(3, api.Reads);
        Assert.Empty(store.Tasks);
        close.SetResult(true);
        Assert.True(await completion);
        await store.WhenIdle();
    }

    [Fact]
    public async Task Timer_ThrowingApi_DoesNotThrow_StatusError()
    {
        var time = Clock();
        var api = new FakeTodoistApi { Tasks = [TaskSorterTests.Make("a")] };
        using var store = Store(api, time);
        await store.RefreshAsync();
        api.ReadError = new InvalidOperationException("offline");
        store.Start();
        time.Advance(TimeSpan.FromMinutes(5));
        await store.WhenIdle();
        Assert.Equal(StoreStatus.Error, store.Status);
        Assert.Equal("offline", store.ErrorMessage);
        Assert.Single(store.Tasks);
    }

    [Fact]
    public async Task Timer_DateChange_ForcesRefresh()
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("UTC-6 store test", TimeSpan.FromHours(-6), "UTC-6", "UTC-6");
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 11, 27, 5, 56, 0, TimeSpan.Zero));
        var api = new FakeTodoistApi { Tasks = [TaskSorterTests.Make("a")] };
        using var store = Store(api, time, zone: zone);
        await store.RefreshAsync();
        Assert.Equal(0, store.OverdueCount);
        store.Start();
        time.Advance(TimeSpan.FromMinutes(5));
        await store.WhenIdle();
        Assert.Equal(2, api.Reads);
        Assert.Equal(1, store.OverdueCount);
    }

    [Fact]
    public async Task Invalidate_ClearsAndRefreshes()
    {
        var api = new FakeTodoistApi { Tasks = [TaskSorterTests.Make("old")] };
        using var store = Store(api);
        await store.RefreshAsync();
        var entered = Signal<bool>();
        var release = Signal<IReadOnlyList<TodoistTask>>();
        api.Read = _ => { entered.SetResult(true); return release.Task; };
        store.Invalidate();
        await entered.Task;
        Assert.Empty(store.Tasks);
        release.SetResult([TaskSorterTests.Make("new")]);
        await store.WhenIdle();
        Assert.Equal("new", Assert.Single(store.Tasks).Id);
        Assert.Equal(2, api.ProjectReads);
    }

    [Fact]
    public async Task Counts_SplitOverdueAndToday()
    {
        var api = new FakeTodoistApi { Tasks = [TaskSorterTests.Make("old", date: new DateOnly(2026, 11, 25)),
            TaskSorterTests.Make("today", hour: 1), TaskSorterTests.Make("undated") with { Due = null }] };
        using var store = Store(api);
        await store.RefreshAsync();
        Assert.Equal(1, store.OverdueCount);
        Assert.Equal(1, store.TodayCount);
    }

    [Fact]
    public async Task ProjectName_UnknownId_RefetchesProjectsOnce()
    {
        var api = new FakeTodoistApi { Tasks = [TaskSorterTests.Make("a", project: "unknown")] };
        using var store = Store(api);
        await store.RefreshAsync();
        Assert.Equal(2, api.ProjectReads);
        Assert.Equal("Work", store.ProjectName("a"));
        Assert.Null(store.ProjectName("unknown"));
        Assert.Null(store.ProjectName("unknown"));
        Assert.Equal(2, api.ProjectReads);
        api.Projects = [new("unknown", "New project")];
        await store.RefreshAsync(true);
        Assert.Equal(3, api.ProjectReads);
        Assert.Equal("New project", store.ProjectName("unknown"));
    }

    [Fact]
    public async Task Postpone_Recurring_ReturnsFalseWithoutApiCall()
    {
        var api = new FakeTodoistApi { Tasks = [TaskSorterTests.Make("a", recurring: true)] };
        using var store = Store(api);
        await store.RefreshAsync();
        Assert.False(await store.PostponeAsync("a", PostponeTarget.Tomorrow));
        Assert.Equal(0, api.Postpones);
        Assert.Single(store.Tasks);
    }

    [Fact]
    public async Task Refresh_Success_StatusReady_TasksSortedBySetting()
    {
        var order = SortOrder.TodoistOrder;
        var api = new FakeTodoistApi { Tasks = [TaskSorterTests.Make("low", priority: 1, dayOrder: 0),
            TaskSorterTests.Make("high", priority: 4, dayOrder: 1)] };
        using var store = Store(api, sort: () => order);
        await store.RefreshAsync();
        Assert.Equal(StoreStatus.Ready, store.Status);
        Assert.Equal(new[] { "low", "high" }, store.Tasks.Select(t => t.Id));
        order = SortOrder.Priority;
        store.Invalidate();
        await store.WhenIdle();
        Assert.Equal(StoreStatus.Ready, store.Status);
        Assert.Equal(new[] { "high", "low" }, store.Tasks.Select(t => t.Id));
    }

    [Fact]
    public async Task Refresh_NewRequest_CancelsAndSerializesPreviousRequest()
    {
        var entered = Signal<bool>();
        var release = Signal<IReadOnlyList<TodoistTask>>();
        var api = new FakeTodoistApi { Read = _ => { entered.SetResult(true); return release.Task; } };
        using var store = Store(api);
        var first = store.RefreshAsync();
        await entered.Task;
        var token = api.LastReadToken;
        var second = store.RefreshAsync(true);
        Assert.True(token.IsCancellationRequested);
        Assert.Equal(1, api.Reads);
        api.Read = null;
        release.SetResult([TaskSorterTests.Make("stale")]);
        await Task.WhenAll(first, second);
        Assert.Equal(2, api.Reads);
        Assert.Empty(store.Tasks);
    }

    [Fact]
    public async Task Refresh_BackgroundWithData_KeepsReady()
    {
        var api = new FakeTodoistApi { Tasks = [TaskSorterTests.Make("a")] };
        using var store = Store(api);
        await store.RefreshAsync();
        var entered = Signal<bool>();
        var release = Signal<IReadOnlyList<TodoistTask>>();
        api.Read = _ => { entered.SetResult(true); return release.Task; };
        var refresh = store.RefreshAsync(true);
        await entered.Task;
        Assert.Equal(StoreStatus.Ready, store.Status);
        release.SetResult(api.Tasks);
        await refresh;
    }

    [Fact]
    public async Task Refresh_FirstRequest_StatusLoadingUntilDataArrives()
    {
        var entered = Signal<bool>();
        var release = Signal<IReadOnlyList<TodoistTask>>();
        var api = new FakeTodoistApi { Read = _ => { entered.SetResult(true); return release.Task; } };
        using var store = Store(api);
        var refresh = store.RefreshAsync();
        await entered.Task;
        Assert.Equal(StoreStatus.Loading, store.Status);
        release.SetResult([]);
        await refresh;
        Assert.Equal(StoreStatus.Ready, store.Status);
    }

    [Fact]
    public async Task Refresh_LocalDateChangesWithinCacheWindow_ForcesRefresh()
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("UTC-6 midnight test", TimeSpan.FromHours(-6), "UTC-6", "UTC-6");
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 11, 27, 5, 59, 50, TimeSpan.Zero));
        var api = new FakeTodoistApi { Tasks = [TaskSorterTests.Make("a")] };
        using var store = Store(api, time, zone: zone);
        await store.RefreshAsync();
        Assert.Equal(1, store.TodayCount);
        time.Advance(TimeSpan.FromSeconds(20));
        await store.RefreshAsync();
        Assert.Equal(2, api.Reads);
        Assert.Equal(1, store.OverdueCount);
        Assert.Equal(0, store.TodayCount);
    }

    [Fact]
    public async Task Postpone_ApiFails_RestoresPosition()
    {
        var api = new FakeTodoistApi { Tasks = [TaskSorterTests.Make("a"), TaskSorterTests.Make("b")],
            ActionError = new InvalidOperationException("offline") };
        using var store = Store(api);
        await store.RefreshAsync();
        Assert.False(await store.PostponeAsync("a", PostponeTarget.NextWeek));
        Assert.Equal(new[] { "a", "b" }, store.Tasks.Select(t => t.Id));
        Assert.Equal(1, api.Postpones);
    }

    [Fact]
    public async Task Postpone_Success_RemovesImmediatelyAndRefreshes()
    {
        var release = Signal<bool>();
        var api = new FakeTodoistApi { Tasks = [TaskSorterTests.Make("a")], Postpone = _ => release.Task };
        using var store = Store(api);
        await store.RefreshAsync();
        var postpone = store.PostponeAsync("a", PostponeTarget.Tomorrow);
        Assert.Empty(store.Tasks);
        Assert.False(postpone.IsCompleted);
        api.Tasks = [];
        release.SetResult(true);
        Assert.True(await postpone);
        await store.WhenIdle();
        Assert.Empty(store.Tasks);
        Assert.Equal(2, api.Reads);
    }

    [Fact]
    public async Task Complete_RecentIdFilteredUntil60Seconds_EvenAfterInvalidate()
    {
        var time = Clock();
        var api = new FakeTodoistApi { Tasks = [TaskSorterTests.Make("a")] };
        using var store = Store(api, time);
        await store.RefreshAsync();
        Assert.True(await store.CompleteAsync("a"));
        await store.WhenIdle();
        store.Invalidate();
        await store.WhenIdle();
        Assert.Empty(store.Tasks);
        time.Advance(TimeSpan.FromSeconds(59));
        await store.RefreshAsync(true);
        Assert.Empty(store.Tasks);
        time.Advance(TimeSpan.FromSeconds(1));
        await store.RefreshAsync(true);
        Assert.Single(store.Tasks);
    }

    [Fact]
    public async Task Refresh_ProjectOrder_FollowsApiOrder()
    {
        var api = new FakeTodoistApi { Projects = [new("b", "First"), new("a", "Second")],
            Tasks = [TaskSorterTests.Make("a", project: "a"), TaskSorterTests.Make("b", project: "b")] };
        using var store = Store(api);
        await store.RefreshAsync();
        Assert.Equal(new[] { "b", "a" }, store.Tasks.Select(t => t.Id));
        await store.RefreshAsync(true);
        Assert.Equal(1, api.ProjectReads);
    }

    [Fact]
    public async Task QuickAdd_Success_RefreshesAndReturnsTask()
    {
        var api = new FakeTodoistApi();
        api.Tasks = [api.Added];
        using var store = Store(api);
        Assert.Equal(api.Added, await store.QuickAddAsync("added today"));
        Assert.Equal(1, api.Adds);
        Assert.Equal(api.Added, Assert.Single(store.Tasks));
        Assert.Equal(StoreStatus.Ready, store.Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task QuickAdd_Failure_SetsErrorAndReturnsNull(bool unauthorized)
    {
        var api = new FakeTodoistApi { ActionError = unauthorized ? new TodoistUnauthorizedException() : new InvalidOperationException("offline") };
        using var store = Store(api);
        Assert.Null(await store.QuickAddAsync("new"));
        Assert.Equal(unauthorized ? StoreStatus.Unauthorized : StoreStatus.Error, store.Status);
        Assert.Equal(api.ActionError!.Message, store.ErrorMessage);
    }

    [Fact]
    public async Task Dispose_CancelsRefreshAndStopsTimer()
    {
        var time = Clock();
        var entered = Signal<bool>();
        var release = Signal<IReadOnlyList<TodoistTask>>();
        var api = new FakeTodoistApi { Read = _ => { entered.SetResult(true); return release.Task; } };
        using var store = Store(api, time);
        store.Start();
        var refresh = store.RefreshAsync();
        await entered.Task;
        var token = api.LastReadToken;
        store.Dispose();
        Assert.True(token.IsCancellationRequested);
        release.SetResult([]);
        await refresh;
        time.Advance(TimeSpan.FromMinutes(10));
        await store.WhenIdle();
        Assert.Equal(1, api.Reads);
    }
}
