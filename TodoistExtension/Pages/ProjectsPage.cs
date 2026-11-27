using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace TodoistExtension;

internal sealed partial class ProjectsPage : DynamicListPage, IDisposable
{
    private readonly TaskStore _store;
    private readonly SettingsManager _settings;
    private readonly object _gate = new();
    private readonly Dictionary<string, ProjectTasksPage> _pages = new(StringComparer.Ordinal);
    private IReadOnlyList<TodoistProject> _projects = Array.Empty<TodoistProject>();
    private string _search = "";
    private Exception? _error;
    private int _loading;
    private bool _loaded;
    private long _version;
    private bool _disposed;

    public ProjectsPage(TaskStore store, SettingsManager settings)
    {
        _store = store;
        _settings = settings;
        Title = "Todoist: Projects";
        Name = "Projects";
        PlaceholderText = "Filter projects";
        Icon = IconHelpers.FromRelativePath(Icons.Logo);
        _store.Changed += StoreChanged;
    }

    private void StoreChanged(object? sender, EventArgs args)
    {
        lock (_gate) { _loaded = false; _version++; }
        RaiseItemsChanged();
    }

    public override IListItem[] GetItems()
    {
        lock (_gate)
        {
            if (_disposed) return Array.Empty<IListItem>();
            if (string.IsNullOrWhiteSpace(_settings.Token))
                return new IListItem[] { new ListItem(_settings.Settings.SettingsPage) { Title = "Set your Todoist API token" } };
            if (!_loaded && Interlocked.CompareExchange(ref _loading, 1, 0) == 0)
            {
                var version = _version;
                _ = Task.Run(() => LoadAsync(false, version));
            }
            if (_error is TodoistUnauthorizedException || _store.Status == StoreStatus.Unauthorized)
                return new IListItem[] { new ListItem(_settings.Settings.SettingsPage) { Title = "Invalid API token" } };
            if (_error is { } error)
                return new IListItem[] { new ListItem(new ReloadPageCommand(Retry)) { Title = "Couldn't reach Todoist", Subtitle = error.Message } };
            var items = new List<IListItem>();
            foreach (var project in _projects)
            {
                var name = project.IsInbox ? "Inbox" : project.Name;
                if (!name.Contains(_search.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
                if (!_pages.TryGetValue(project.Id, out var page))
                {
                    page = new ProjectTasksPage(_store, _settings, project.Id, name);
                    _pages.Add(project.Id, page);
                }
                items.Add(new ListItem(page)
                {
                    Title = name,
                    Icon = TaskItemFactory.ProjectIcon(project.Color),
                    MoreCommands = new IContextItem[]
                    {
                        new CommandContextItem(new UseProjectInDockCommand(_store, project.Id, name)) { Title = "Use in Dock" },
                    },
                });
            }
            if (items.Count == 0) items.Add(new ListItem(new NoOpCommand()) { Title = _loaded ? "No projects" : "Loading Todoist…" });
            return items.ToArray();
        }
    }

    private void Retry()
    {
        lock (_gate)
        {
            if (Interlocked.CompareExchange(ref _loading, 1, 0) != 0) return;
            var version = _version;
            _ = Task.Run(() => LoadAsync(true, version));
        }
    }

    private async Task LoadAsync(bool force, long version)
    {
        IsLoading = true;
        try
        {
            var projects = await _store.GetProjectsAsync(force).ConfigureAwait(false);
            lock (_gate) { _projects = projects; _error = null; }
        }
        catch (Exception ex) { lock (_gate) _error = ex; }
        finally
        {
            lock (_gate) _loaded = version == _version;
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
        _store.Changed -= StoreChanged;
        lock (_gate)
        {
            _disposed = true;
            foreach (var page in _pages.Values) page.Dispose();
            _pages.Clear();
        }
        GC.SuppressFinalize(this);
    }
}

internal sealed partial class ReloadPageCommand(Action reload) : InvokableCommand
{
    public override ICommandResult Invoke()
    {
        reload();
        return CommandResult.KeepOpen();
    }
}
