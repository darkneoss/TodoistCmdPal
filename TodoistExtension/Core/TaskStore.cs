using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TodoistExtension;

public enum StoreStatus { NoToken, Loading, Ready, Unauthorized, Error }

public sealed record DockState(string? Pin, string? SourceProjectId = null, string? SourceProjectName = null)
{
    public static DockState? FromJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind == JsonValueKind.String) return new DockState(root.GetString());
        if (root.ValueKind != JsonValueKind.Object) return null;
        return new DockState(Read(root, "pin"), Read(root, "sourceProjectId"), Read(root, "sourceProjectName"));
    }

    private static string? Read(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}

public sealed partial class TaskStore : IDisposable
{
    private readonly object _gate = new();
    private readonly Action<string?> _savePin;
    private readonly Action<DockState>? _saveDock;
    private (string ProjectId, string ProjectName)? _dockSource;
    public string? DockSourceProjectId { get { lock (_gate) return _dockSource?.ProjectId; } }
    public string? DockSourceName { get { lock (_gate) return _dockSource?.ProjectName; } }
    public IReadOnlyList<TodoistTask> DockList
    {
        get
        {
            lock (_gate) return _dockSource is { } source
                ? _projectTasks.TryGetValue(source.ProjectId, out var cached) ? cached.Tasks : Array.Empty<TodoistTask>()
                : _tasks;
        }
    }
    private string? _restorePin;
    private TodoistTask? _dockTask;
    public TodoistTask? DockTask { get { lock (_gate) { var list = DockList; return _dockTask ?? (list.Count > 0 ? list[0] : null); } } }
    public bool HasDockPin { get { lock (_gate) return _dockTask is not null; } }
    public string? ProjectColor(string id) { lock (_gate) return _projects?.FirstOrDefault(p => p.Id == id)?.Color; }

    public void SetDockTask(TodoistTask? task)
    {
        lock (_gate)
        {
            if (_disposed) return;
            _restorePin = null;
            _dockTask = task;
            SavePin();
        }
        Notify();
    }

    public void ClearDockTask() => SetDockTask(null);

    public void SetDockSource(string? projectId, string? projectName)
    {
        lock (_gate)
        {
            if (_disposed) return;
            _dockSource = string.IsNullOrWhiteSpace(projectId) ? null : (projectId, projectName ?? projectId);
            SavePin();
        }
        Notify();
        _ = RefreshAsync(true);
    }

    private void ValidateDockSource()
    {
        if (_dockSource is { } source && _projects is { } projects && !projects.Any(p => p.Id == source.ProjectId))
        {
            _dockSource = null;
            SavePin();
        }
    }

    public void MoveDock(int delta)
    {
        lock (_gate)
        {
            var list = DockList;
            if (_disposed || list.Count == 0) return;
            var index = list.ToList().FindIndex(t => t.Id == (_dockTask ?? list[0]).Id);
            // An external pin enters the source list at the appropriate end.
            if (index < 0) index = delta < 0 ? 0 : -1;
            var next = (int)(((long)index + delta) % list.Count);
            if (next < 0) next += list.Count;
            _dockTask = list[next];
            _restorePin = null;
            SavePin();
        }
        Notify();
    }

    private void SavePin()
    {
        try
        {
            var pin = _dockTask?.Id ?? _restorePin;
            _savePin(pin);
            _saveDock?.Invoke(new DockState(pin, _dockSource?.ProjectId, _dockSource?.ProjectName));
        }
        catch (Exception) { } // Persistence failure must not undo a successful task action.
    }
    private readonly ITodoistApi _api;
    private readonly Func<string> _token;
    private readonly Func<SortOrder> _sort;
    private readonly TimeProvider _time;
    private readonly TimeZoneInfo _zone;
    private readonly Dictionary<string, DateTimeOffset> _completed = new(StringComparer.Ordinal);
    private readonly HashSet<string> _pending = new(StringComparer.Ordinal);
    private IReadOnlyList<TodoistTask> _tasks = Array.Empty<TodoistTask>();
    private IReadOnlyList<TodoistProject>? _projects;
    private readonly SemaphoreSlim _projectReads = new(1, 1);
    private readonly Dictionary<string, (DateTimeOffset At, IReadOnlyList<TodoistTask> Tasks)> _projectTasks = new(StringComparer.Ordinal);
    private StoreStatus _status = StoreStatus.NoToken;
    private string? _error;
    private DateTimeOffset? _lastRefresh;
    private DateOnly? _lastDate;
    // Any attempt, successful or not, counts for the 60 s dedup: pages call RefreshAsync from GetItems,
    // and a failed or token-less refresh raises Changed, which makes the host call GetItems again.
    private DateTimeOffset? _lastAttempt;
    private long _epoch;
    private Task _refresh = Task.CompletedTask;
    private CancellationTokenSource? _refreshCancellation;
    private readonly CancellationTokenSource _lifetime = new();
    private ITimer? _timer;
    private bool _disposed;

    public TaskStore(ITodoistApi api, Func<string> token, Func<SortOrder> sort, TimeProvider time)
        : this(api, token, sort, time, TimeZoneInfo.Local) { }

    public TaskStore(ITodoistApi api, Func<string> token, Func<SortOrder> sort, TimeProvider time, TimeZoneInfo zone,
        Func<string?>? loadPin = null, Action<string?>? savePin = null,
        Func<DockState?>? loadDock = null, Action<DockState>? saveDock = null)
    {
        ArgumentNullException.ThrowIfNull(api);
        ArgumentNullException.ThrowIfNull(token);
        ArgumentNullException.ThrowIfNull(sort);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(zone);
        (_api, _token, _sort, _time, _zone) = (api, token, sort, time, zone);
        _savePin = savePin ?? (_ => { });
        _saveDock = saveDock;
        try
        {
            var state = loadDock?.Invoke();
            _restorePin = state?.Pin ?? loadPin?.Invoke();
            if (state?.SourceProjectId is { Length: > 0 } id)
                _dockSource = (id, state.SourceProjectName ?? id);
        }
        catch (Exception) { }
    }

    private DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(_time.GetUtcNow(), _zone).DateTime);
    public StoreStatus Status { get { lock (_gate) return _status; } }
    public string? ErrorMessage { get { lock (_gate) return _error; } }
    public IReadOnlyList<TodoistTask> Tasks { get { lock (_gate) return _tasks; } }
    public int OverdueCount { get { lock (_gate) return _tasks.Count(t => TaskSorter.IsOverdue(t, Today)); } }
    public int TodayCount { get { lock (_gate) return _tasks.Count(t => t.Due?.Date == Today && !TaskSorter.IsOverdue(t, Today)); } }
    public string? ProjectName(string projectId) { lock (_gate) return _projects?.FirstOrDefault(p => p.Id == projectId)?.Name; }
    public event EventHandler? Changed;

    // Subscriber failures must not turn a timer or detached refresh into an unobserved exception.
    private void Notify()
    {
        var handlers = Changed;
        if (handlers is null) return;
        foreach (EventHandler handler in handlers.GetInvocationList())
        {
            try { handler(this, EventArgs.Empty); }
            catch (Exception) { }
        }
    }

    public Task RefreshAsync(bool force = false)
    {
        CancellationTokenSource? previousCancellation;
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task result;
        lock (_gate)
        {
            if (_disposed) return Task.CompletedTask;
            if (!force && _lastAttempt is { } last && _time.GetUtcNow() - last < TimeSpan.FromSeconds(60) &&
                DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(last, _zone).DateTime) == Today)
                return _refresh;
            _lastAttempt = _time.GetUtcNow();
            previousCancellation = _refreshCancellation;
            var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            _refreshCancellation = cancellation;
            result = RunRefreshAsync(start.Task, _refresh, cancellation);
            _refresh = result;
        }
        // Cancellation callbacks and Changed handlers run outside the state lock.
        try { previousCancellation?.Cancel(); }
        catch (Exception) { }
        finally { start.SetResult(); }
        return result;
    }

    private async Task RunRefreshAsync(Task start, Task previous, CancellationTokenSource cancellation)
    {
        try
        {
            await start.ConfigureAwait(false);
            await previous.ConfigureAwait(false);
            var ct = cancellation.Token;
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                long epoch;
                IReadOnlyList<TodoistProject>? projects;
                bool changed;
                StoreStatus next;
                lock (_gate)
                {
                    epoch = _epoch;
                    projects = _projects;
                    next = string.IsNullOrWhiteSpace(_token()) ? StoreStatus.NoToken
                        : _lastRefresh is null && _tasks.Count == 0 ? StoreStatus.Loading
                        : _status == StoreStatus.Loading ? StoreStatus.Ready : _status;
                    changed = next != _status;
                    _status = next;
                    if (next == StoreStatus.NoToken) _error = null;
                }
                // Only notify on a real change, so a token-less store does not drive a GetItems/refresh loop.
                if (changed) Notify();
                if (next == StoreStatus.NoToken) return;
                if (projects is null) projects = await _api.GetProjectsAsync(ct).ConfigureAwait(false);
                var tasks = await _api.GetTodayAndOverdueAsync(ct).ConfigureAwait(false);
                if (tasks.Any(t => !projects.Any(p => p.Id == t.ProjectId)))
                    projects = await _api.GetProjectsAsync(ct).ConfigureAwait(false);
                string? sourceId;
                lock (_gate)
                {
                    if (_disposed || ct.IsCancellationRequested) return;
                    if (epoch != _epoch) continue;
                    _projects = projects;
                    ValidateDockSource();
                    sourceId = _dockSource?.ProjectId;
                    if (sourceId is not null) _projectTasks.Remove(sourceId);
                }
                if (sourceId is not null) await GetProjectTasksAsync(sourceId).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                lock (_gate)
                {
                    if (_disposed || ct.IsCancellationRequested) return;
                    if (epoch != _epoch) continue;
                    var now = _time.GetUtcNow();
                    foreach (var id in _completed.Where(p => now - p.Value >= TimeSpan.FromSeconds(60)).Select(p => p.Key).ToArray())
                        _completed.Remove(id);
                    _tasks = TaskSorter.Sort(tasks.Where(t => !_completed.ContainsKey(t.Id) && !_pending.Contains(t.Id)),
                        _sort(), Today, projects.Select(p => p.Id).ToArray());
                    if (_restorePin is { } pin)
                    {
                        _dockTask = _tasks.Concat(DockList).FirstOrDefault(t => t.Id == pin);
                        _restorePin = null;
                        SavePin();
                    }
                    else if (_dockTask is { } pinned)
                    {
                        _dockTask = _tasks.FirstOrDefault(t => t.Id == pinned.Id) ?? pinned;
                    }
                    _projects = projects;
                    _lastRefresh = now;
                    _lastDate = Today;
                    _status = StoreStatus.Ready;
                    _error = null;
                }
                Notify();
                return;
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception ex)
        {
            lock (_gate)
            {
                if (_disposed || cancellation.IsCancellationRequested) return;
                SetError(ex);
            }
            Notify();
        }
        finally { cancellation.Dispose(); }
    }

    private void SetError(Exception ex)
    {
        _status = ex is TodoistUnauthorizedException ? StoreStatus.Unauthorized : StoreStatus.Error;
        _error = ex.Message;
    }

    public async Task<IReadOnlyList<TodoistProject>> GetProjectsAsync(bool force = false)
    {
        await _projectReads.WaitAsync(_lifetime.Token).ConfigureAwait(false);
        try
        {
            while (true)
            {
                long epoch;
                lock (_gate)
                {
                    if (string.IsNullOrWhiteSpace(_token())) throw new TodoistUnauthorizedException();
                    if (!force && _projects is { } cached) return ProjectList.Order(cached);
                    epoch = _epoch;
                }
                var projects = await _api.GetProjectsAsync(_lifetime.Token).ConfigureAwait(false);
                bool sourceChanged;
                lock (_gate)
                {
                    if (epoch != _epoch) continue;
                    _projects = projects.ToArray();
                    var previousSource = _dockSource;
                    ValidateDockSource();
                    sourceChanged = previousSource != _dockSource;
                }
                if (sourceChanged) Notify();
                return ProjectList.Order(projects);
            }
        }
        finally { _projectReads.Release(); }
    }

    // API failures propagate to the page, which presents a retry/settings row; failures are not cached.
    public async Task<IReadOnlyList<TodoistTask>> GetProjectTasksAsync(string projectId)
    {
        await _projectReads.WaitAsync(_lifetime.Token).ConfigureAwait(false);
        try
        {
            while (true)
            {
                long epoch;
                lock (_gate)
                {
                    if (string.IsNullOrWhiteSpace(_token())) throw new TodoistUnauthorizedException();
                    if (_projectTasks.TryGetValue(projectId, out var cached) &&
                        _time.GetUtcNow() - cached.At < TimeSpan.FromSeconds(60)) return cached.Tasks;
                    epoch = _epoch;
                }
                var tasks = await _api.GetProjectTasksAsync(projectId, _lifetime.Token).ConfigureAwait(false);
                TodoistTask[] ordered;
                bool sourceChanged;
                lock (_gate)
                {
                    if (epoch != _epoch) continue;
                    ordered = tasks.Where(t => !_pending.Contains(t.Id) &&
                        (!_completed.TryGetValue(t.Id, out var at) || _time.GetUtcNow() - at >= TimeSpan.FromSeconds(60)))
                        .OrderBy(t => t.ChildOrder).ToArray();
                    _projectTasks[projectId] = (_time.GetUtcNow(), ordered);
                    sourceChanged = _dockSource?.ProjectId == projectId;
                    if (sourceChanged)
                    {
                        if (_dockTask is { } pinned) _dockTask = ordered.FirstOrDefault(t => t.Id == pinned.Id) ?? pinned;
                    }
                }
                if (sourceChanged) Notify();
                return ordered;
            }
        }
        finally { _projectReads.Release(); }
    }

    public Task<bool> CompleteAsync(string id) => MutateByIdAsync(id, null);
    public Task<bool> PostponeAsync(string id, PostponeTarget target) => MutateByIdAsync(id, target);
    public Task<bool> CompleteAsync(TodoistTask task) => MutateAsync(task, null);
    public Task<bool> PostponeAsync(TodoistTask task, PostponeTarget target) => MutateAsync(task, target);

    private Task<bool> MutateByIdAsync(string id, PostponeTarget? target)
    {
        TodoistTask? task;
        lock (_gate) task = _tasks.FirstOrDefault(t => t.Id == id);
        return task is null ? Task.FromResult(false) : MutateAsync(task, target);
    }

    private async Task<bool> MutateAsync(TodoistTask task, PostponeTarget? target)
    {
        var id = task.Id;
        int index;
        lock (_gate)
        {
            index = _tasks.ToList().FindIndex(t => t.Id == id);
            if (_disposed || _pending.Contains(id)) return false;
            if (target.HasValue && !PostponeRequest.CanPostpone(task)) return false;
            if (string.IsNullOrWhiteSpace(_token())) { _status = StoreStatus.NoToken; return false; }
            _epoch++;
            _projectTasks.Remove(task.ProjectId);
            _pending.Add(id);
            if (!target.HasValue) _completed[id] = _time.GetUtcNow();
            _tasks = _tasks.Where(t => t.Id != id).ToArray();
        }
        Notify();
        try
        {
            if (target is { } value) await _api.PostponeAsync(task, value, Today, _lifetime.Token).ConfigureAwait(false);
            else await _api.CloseAsync(id, _lifetime.Token).ConfigureAwait(false);
            lock (_gate)
            {
                _pending.Remove(id);
                _epoch++;
                _projectTasks.Remove(task.ProjectId);
                if (!target.HasValue) _completed[id] = _time.GetUtcNow();
                if (_dockTask?.Id == id)
                {
                    _dockTask = null;
                    SavePin();
                }
            }
            Notify();
            _ = RefreshAsync(true);
            return true;
        }
        catch (Exception ex)
        {
            lock (_gate)
            {
                _pending.Remove(id);
                _completed.Remove(id);
                _projectTasks.Remove(task.ProjectId);
                if (index >= 0)
                {
                    var restored = _tasks.Where(t => t.Id != id).ToList();
                    restored.Insert(Math.Min(index, restored.Count), task);
                    _tasks = restored.ToArray();
                }
                _epoch++;
                SetError(ex);
            }
            Notify();
            return false;
        }
    }

    public async Task<TodoistTask?> QuickAddAsync(string text)
    {
        try
        {
            lock (_gate)
            {
                if (_disposed) return null;
                if (string.IsNullOrWhiteSpace(_token())) { _status = StoreStatus.NoToken; return null; }
                _epoch++;
            }
            var task = await _api.QuickAddAsync(text, _lifetime.Token).ConfigureAwait(false);
            lock (_gate) { _epoch++; _projectTasks.Remove(task.ProjectId); }
            await RefreshAsync(true).ConfigureAwait(false);
            return task;
        }
        catch (Exception ex)
        {
            lock (_gate) SetError(ex);
            Notify();
            return null;
        }
    }

    public void Invalidate()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _epoch++;
            _lastRefresh = null;
            _lastAttempt = null;
            _projects = null;
            _projectTasks.Clear();
            _tasks = Array.Empty<TodoistTask>();
        }
        Notify();
        _ = RefreshAsync(true);
    }

    public void Start()
    {
        lock (_gate)
        {
            if (_disposed || _timer is not null) return;
            _timer = _time.CreateTimer(state =>
            {
                try { _ = RefreshAsync(true); }
                catch (Exception) { }
            }, null, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5));
        }
    }

    internal async Task WhenIdle()
    {
        while (true)
        {
            Task current;
            lock (_gate) current = _refresh;
            await current.ConfigureAwait(false);
            lock (_gate) { if (ReferenceEquals(current, _refresh)) return; }
        }
    }

    public void Dispose()
    {
        ITimer? timer;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            timer = _timer;
            _timer = null;
        }
        timer?.Dispose();
        _lifetime.Cancel();
        _lifetime.Dispose();
    }
}
