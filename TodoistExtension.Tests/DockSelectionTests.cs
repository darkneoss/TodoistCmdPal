using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace TodoistExtension.Tests;

public class DockSelectionTests
{
    private static TaskStore Store(FakeTodoistApi api, Func<string?>? load = null, Action<string?>? save = null) =>
        new(api, () => "token", () => SortOrder.TodoistOrder,
            new FakeTimeProvider(new DateTimeOffset(2026, 11, 26, 12, 0, 0, TimeSpan.Zero)), TimeZoneInfo.Utc, load, save);

    [Fact]
    public async Task DockTask_DefaultsToFirst()
    {
        var a = TaskSorterTests.Make("a");
        using var store = Store(new FakeTodoistApi { Tasks = new[] { a, TaskSorterTests.Make("b") } });
        Assert.Null(store.DockTask);
        await store.RefreshAsync();
        Assert.Equal(a, store.DockTask);
        Assert.False(store.HasDockPin);
    }

    [Fact]
    public async Task SetDockTask_PinsEvenIfNotInToday()
    {
        using var store = Store(new FakeTodoistApi { Tasks = new[] { TaskSorterTests.Make("a") } });
        await store.RefreshAsync();
        var outside = TaskSorterTests.Make("outside");
        var changes = 0;
        store.Changed += (_, _) => changes++;
        store.SetDockTask(outside);
        await store.RefreshAsync(true);
        Assert.Equal(outside, store.DockTask);
        Assert.True(store.HasDockPin);
        store.ClearDockTask();
        Assert.Equal("a", store.DockTask!.Id);
        Assert.False(store.HasDockPin);
        Assert.Equal(3, changes);
    }

    [Fact]
    public async Task MoveDock_WrapsBothWays()
    {
        using var store = Store(new FakeTodoistApi { Tasks = new[] { TaskSorterTests.Make("a"), TaskSorterTests.Make("b"), TaskSorterTests.Make("c") } });
        await store.RefreshAsync();
        store.MoveDock(-1);
        Assert.Equal("c", store.DockTask!.Id);
        store.MoveDock(1);
        Assert.Equal("a", store.DockTask!.Id);
        store.MoveDock(1);
        Assert.Equal("b", store.DockTask!.Id);
        Assert.True(store.HasDockPin);
        store.SetDockTask(TaskSorterTests.Make("outside"));
        store.MoveDock(-1);
        Assert.Equal("c", store.DockTask!.Id);
        store.SetDockTask(TaskSorterTests.Make("outside"));
        store.MoveDock(1);
        Assert.Equal("a", store.DockTask!.Id);
    }

    [Fact]
    public async Task Complete_PinnedTask_ReleasesPin()
    {
        string? saved = "a";
        var a = TaskSorterTests.Make("a");
        using var store = Store(new FakeTodoistApi { Tasks = new[] { a, TaskSorterTests.Make("b") } }, save: id => saved = id);
        await store.RefreshAsync();
        store.SetDockTask(a);
        Assert.True(await store.CompleteAsync(a));
        await store.WhenIdle();
        Assert.False(store.HasDockPin);
        Assert.Null(saved);
        Assert.Equal("b", store.DockTask!.Id);
    }

    [Fact]
    public async Task Pin_RestoredFromSave_DroppedIfMissing()
    {
        string? saved = null;
        var api = new FakeTodoistApi { Tasks = new[] { TaskSorterTests.Make("a"), TaskSorterTests.Make("b") } };
        using (var first = Store(api, save: id => saved = id)) first.SetDockTask(api.Tasks[1]);
        Assert.Equal("b", saved);
        using (var restored = Store(api, () => saved, id => saved = id))
        {
            await restored.RefreshAsync();
            Assert.Equal("b", restored.DockTask!.Id);
            Assert.True(restored.HasDockPin);
        }
        api.Tasks = new[] { api.Tasks[0] };
        using var missing = Store(api, () => saved, id => saved = id);
        await missing.RefreshAsync();
        Assert.False(missing.HasDockPin);
        Assert.Null(saved);
        Assert.Equal("a", missing.DockTask!.Id);
    }

    [Fact]
    public async Task Postpone_PinnedProjectTask_ReleasesPin()
    {
        using var store = Store(new FakeTodoistApi());
        var task = TaskSorterTests.Make("outside");
        store.SetDockTask(task);
        Assert.True(await store.PostponeAsync(task, PostponeTarget.Tomorrow));
        await store.WhenIdle();
        Assert.False(store.HasDockPin);
        Assert.Null(store.DockTask);
    }

    [Fact]
    public async Task FailedAction_KeepsPin()
    {
        using var store = Store(new FakeTodoistApi { ActionError = new InvalidOperationException("offline") });
        var task = TaskSorterTests.Make("outside");
        store.SetDockTask(task);
        Assert.False(await store.CompleteAsync(task));
        Assert.Equal(task, store.DockTask);
        Assert.True(store.HasDockPin);
    }
}
