using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace TodoistExtension.Tests;

public class DockSourceTests
{
    private static TaskStore Store(FakeTodoistApi api, FakeTimeProvider? time = null,
        Func<DockState?>? load = null, Action<DockState>? save = null) =>
        new(api, () => "token", () => SortOrder.TodoistOrder,
            time ?? new FakeTimeProvider(new DateTimeOffset(2026, 11, 26, 12, 0, 0, TimeSpan.Zero)),
            TimeZoneInfo.Utc, loadDock: load, saveDock: save);

    private static FakeTodoistApi Api() => new()
    {
        Tasks = new[] { TaskSorterTests.Make("today") },
        ProjectTasks = new[]
        {
            TaskSorterTests.Make("second", child: 2),
            TaskSorterTests.Make("first", child: 1) with { Due = null },
        },
    };

    [Fact]
    public void DockSource_PersistenceJson_ReadsLegacyAndObjectShapes()
    {
        Assert.Equal(new DockState("legacy"), DockState.FromJson("\"legacy\""));
        Assert.Null(DockState.FromJson("null"));
        Assert.Equal(new DockState("pinned", "a", "Work"),
            DockState.FromJson("{\"pin\":\"pinned\",\"sourceProjectId\":\"a\",\"sourceProjectName\":\"Work\"}"));
        Assert.Equal(new DockState(null),
            DockState.FromJson("{\"pin\":null,\"sourceProjectId\":null,\"sourceProjectName\":null}"));
    }

    [Fact]
    public async Task DockSource_Project_UsesProjectTasksInChildOrder()
    {
        using var store = Store(Api());
        var arrivals = 0;
        store.Changed += (_, _) => { if (store.DockList.Count == 2) arrivals++; };
        store.SetDockSource("a", "Work");
        await store.WhenIdle();
        Assert.Equal(new[] { "first", "second" }, store.DockList.Select(t => t.Id));
        Assert.Equal("first", store.DockTask?.Id);
        Assert.True(arrivals > 0);
        Assert.Equal("today", Assert.Single(store.Tasks).Id);
    }

    [Fact]
    public async Task DockSource_MoveDock_WalksProjectList()
    {
        using var store = Store(Api());
        store.SetDockSource("a", "Work");
        await store.WhenIdle();
        store.MoveDock(1);
        Assert.Equal("second", store.DockTask?.Id);
        store.MoveDock(1);
        Assert.Equal("first", store.DockTask?.Id);
        store.MoveDock(-1);
        Assert.Equal("second", store.DockTask?.Id);
    }

    [Fact]
    public async Task DockSource_PinnedTaskStillWins()
    {
        using var store = Store(Api());
        var pinned = TaskSorterTests.Make("outside", project: "other");
        store.SetDockTask(pinned);
        store.SetDockSource("a", "Work");
        await store.WhenIdle();
        Assert.Equal(pinned, store.DockTask);
        store.ClearDockTask();
        Assert.Equal("first", store.DockTask?.Id);
    }

    [Fact]
    public async Task DockSource_PersistedAndRestored()
    {
        DockState? saved = null;
        var api = Api();
        using (var store = Store(api, save: state => saved = state))
        {
            store.SetDockSource("a", "Work");
            await store.WhenIdle();
            store.SetDockTask(api.ProjectTasks[0]);
        }
        Assert.Equal(new DockState("second", "a", "Work"), saved);
        using var restored = Store(api, load: () => saved);
        await restored.RefreshAsync();
        Assert.Equal("a", restored.DockSourceProjectId);
        Assert.Equal("Work", restored.DockSourceName);
        Assert.Equal("second", restored.DockTask?.Id);
        Assert.True(restored.HasDockPin);
    }

    [Fact]
    public async Task DockSource_MissingProject_FallsBackToToday()
    {
        DockState? saved = null;
        using var store = Store(Api(), load: () => new DockState(null, "deleted", "Gone"), save: state => saved = state);
        await store.RefreshAsync();
        Assert.Null(store.DockSourceProjectId);
        Assert.Null(store.DockSourceName);
        Assert.Equal("today", store.DockTask?.Id);
        Assert.Equal(new DockState(null), saved);
    }

    [Fact]
    public async Task DockSource_BackToToday_ClearsSource()
    {
        DockState? saved = null;
        using var store = Store(Api(), save: state => saved = state);
        store.SetDockSource("a", "Work");
        await store.WhenIdle();
        store.SetDockSource(null, null);
        await store.WhenIdle();
        Assert.Null(store.DockSourceProjectId);
        Assert.Null(store.DockSourceName);
        Assert.Same(store.Tasks, store.DockList);
        Assert.Equal("today", store.DockTask?.Id);
        Assert.Equal(new DockState(null), saved);
    }

    [Fact]
    public async Task DockSource_ForcedRefreshAndTimer_ReloadProjectWithinCacheWindow()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 11, 26, 12, 0, 0, TimeSpan.Zero));
        var api = Api();
        using var store = Store(api, time);
        store.SetDockSource("a", "Work");
        await store.WhenIdle();
        api.ProjectTasks = new[] { TaskSorterTests.Make("updated") };
        await store.RefreshAsync(true);
        Assert.Equal("updated", Assert.Single(store.DockList).Id);
        Assert.Equal(2, api.ProjectTaskReads);
        store.Start();
        time.Advance(TimeSpan.FromMinutes(5));
        await store.WhenIdle();
        Assert.Equal(3, api.ProjectTaskReads);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DockSource_Mutation_RefreshesProject(bool postpone)
    {
        var api = Api();
        using var store = Store(api);
        store.SetDockSource("a", "Work");
        await store.WhenIdle();
        var task = api.ProjectTasks[0];
        api.ProjectTasks = Array.Empty<TodoistTask>();
        Assert.True(postpone ? await store.PostponeAsync(task, PostponeTarget.Tomorrow) : await store.CompleteAsync(task));
        await store.WhenIdle();
        Assert.Empty(store.DockList);
        Assert.Equal(2, api.ProjectTaskReads);
    }
}
