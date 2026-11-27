using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace TodoistExtension;

internal sealed partial class ProjectTasksPage : DynamicListPage, IDisposable
{
    private readonly TaskStore _store;
    private readonly SettingsManager _settings;
    private readonly string? _projectId;
    private readonly bool _inbox;
    private readonly string _projectName;
    private readonly object _gate = new();
    private IReadOnlyList<TodoistTask> _tasks = Array.Empty<TodoistTask>();
    private Exception? _error;
    private string _search = "";
    private DateTimeOffset _lastAttempt = DateTimeOffset.MinValue;
    private int _loading;
    private long _version;
    private bool _disposed;

    public ProjectTasksPage(TaskStore store, SettingsManager settings, string? projectId = null, string projectName = "Inbox", bool inbox = false)
    {
        _store = store;
        _settings = settings;
        _projectId = projectId;
        _projectName = projectName;
        _inbox = inbox;
        Title = "Todoist: " + projectName;
        Name = projectName;
        PlaceholderText = "Filter tasks and labels";
        Icon = IconHelpers.FromRelativePath(Icons.Logo);
        _store.Changed += StoreChanged;
    }

    private void StoreChanged(object? sender, EventArgs args)
    {
        lock (_gate) { _lastAttempt = DateTimeOffset.MinValue; _version++; }
        RaiseItemsChanged();
    }

    public override IListItem[] GetItems()
    {
        lock (_gate)
        {
            if (_disposed) return Array.Empty<IListItem>();
            if (string.IsNullOrWhiteSpace(_settings.Token))
                return new IListItem[] { new ListItem(_settings.Settings.SettingsPage) { Title = "Set your Todoist API token" } };
            // GetItems also runs on opening/returning. The store owns the 60-second data cache.
            if (DateTimeOffset.UtcNow - _lastAttempt >= TimeSpan.FromSeconds(60)) StartLoad();
            if (_error is TodoistUnauthorizedException || _store.Status == StoreStatus.Unauthorized)
                return new IListItem[] { new ListItem(_settings.Settings.SettingsPage) { Title = "Invalid API token" } };
            if (_error is { } error)
                return new IListItem[] { new ListItem(new ReloadPageCommand(Retry)) { Title = "Couldn't reach Todoist", Subtitle = error.Message } };
            var query = _search.Trim();
            var items = _tasks.Where(t => query.Length == 0 || t.Content.Contains(query, StringComparison.OrdinalIgnoreCase)
                    || t.Labels.Any(label => label.Contains(query, StringComparison.OrdinalIgnoreCase)))
                .Select(t => (IListItem)TaskItemFactory.Create(_store, _settings, t, _projectName)).ToArray();
            return items.Length > 0 ? items : new IListItem[] { new ListItem(new NoOpCommand())
                { Title = _loading != 0 ? "Loading Todoist…" : "No tasks" } };
        }
    }

    private void Retry() { lock (_gate) { _lastAttempt = DateTimeOffset.MinValue; StartLoad(); } }

    private void StartLoad()
    {
        if (Interlocked.CompareExchange(ref _loading, 1, 0) != 0) return;
        _lastAttempt = DateTimeOffset.UtcNow;
        var version = _version;
        _ = Task.Run(() => LoadAsync(version));
    }

    private async Task LoadAsync(long version)
    {
        IsLoading = true;
        try
        {
            var id = _projectId;
            if (_inbox) id = (await _store.GetProjectsAsync().ConfigureAwait(false)).FirstOrDefault(p => p.IsInbox)?.Id;
            if (id is null) throw new InvalidOperationException("Inbox project was not found.");
            var tasks = await _store.GetProjectTasksAsync(id).ConfigureAwait(false);
            lock (_gate) { _tasks = tasks; _error = null; }
        }
        catch (Exception ex) { lock (_gate) { _tasks = Array.Empty<TodoistTask>(); _error = ex; } }
        finally
        {
            lock (_gate) { if (version != _version) _lastAttempt = DateTimeOffset.MinValue; }
            Interlocked.Exchange(ref _loading, 0);
            IsLoading = false;
            RaiseItemsChanged();
        }
    }

    public override void UpdateSearchText(string oldSearch, string newSearch)
    {
        lock (_gate) _search = newSearch;
        RaiseItemsChanged();
    }

    public void Dispose()
    {
        lock (_gate) _disposed = true;
        _store.Changed -= StoreChanged;
        GC.SuppressFinalize(this);
    }
}
