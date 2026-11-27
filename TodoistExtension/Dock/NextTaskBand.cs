using System;
using System.Collections.Generic;
using System.Threading;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace TodoistExtension;

// WrappedDockItem is a CommandItem whose command is a list rendered as one band.
internal sealed partial class NextTaskBand : WrappedDockItem, IDisposable
{
    internal const string BandId = "darkneoss.todoist.nextTask";
    private readonly object _gate = new();
    private readonly TaskStore _store;
    private readonly SettingsManager _settings;
    private readonly TodayPage _todayPage;
    private readonly Timer _timer;
    private bool _pending;
    private bool _disposed;

    internal NextTaskBand(TaskStore store, SettingsManager settings, TodayPage todayPage)
        : base([], BandId, "Todoist: Next task")
    {
        _store = store;
        _settings = settings;
        _todayPage = todayPage;
        Icon = IconHelpers.FromRelativePath(Icons.Logo);
        _timer = new Timer(UpdateFromTimer, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        try
        {
            Update();
            _store.Changed += StoreChanged;
        }
        catch
        {
            _timer.Dispose();
            throw;
        }
    }

    private void StoreChanged(object? sender, EventArgs args)
    {
        lock (_gate)
        {
            if (_disposed || _pending) return;
            _pending = true;
            _timer.Change(TimeSpan.FromMilliseconds(150), Timeout.InfiniteTimeSpan);
        }
    }

    private void UpdateFromTimer(object? state)
    {
        lock (_gate)
        {
            if (_disposed) return;
            try { Update(); }
            catch (Exception) { } // Host notifications must never escape a timer callback.
            finally { _pending = false; }
        }
    }

    private void Update()
    {
        var tasks = _store.DockList;
        var next = _store.DockTask;
        var status = string.IsNullOrWhiteSpace(_settings.Token) ? StoreStatus.NoToken : _store.Status;
        var view = BandView.For(status, next, _store.OverdueCount, _store.TodayCount, _store.DockSourceName, tasks.Count);
        // Replace the body too: the host reads extended label-width attributes when
        // materializing it, including when a setting returns from Wide to Default.
        ICommand command = status switch
        {
            StoreStatus.NoToken or StoreStatus.Unauthorized => _settings.Settings.SettingsPage,
            StoreStatus.Error => new RefreshTasksCommand(_store),
            _ => next is null ? _todayPage : new OpenTaskCommand(next),
        };
        var body = new DockBodyItem(command, _settings) { Title = view.Title, Subtitle = view.Subtitle };
        var actionable = status is not (StoreStatus.NoToken or StoreStatus.Unauthorized or StoreStatus.Error);
        Icon = body.Icon = next is null ? IconHelpers.FromRelativePath(Icons.Logo) : TaskItemFactory.PriorityIcon(next.PriorityLevel);
        var context = next is not null && actionable
            ? TaskItemFactory.Actions(_store, _settings, next, CommandResult.Dismiss()) : new List<IContextItem>();
        if (_store.DockSourceProjectId is not null)
            context.Add(new CommandContextItem(new BackToTodayCommand(_store)) { Title = "Back to Today" });
        context.Add(new CommandContextItem(_todayPage) { Title = "Choose task…" });
        if (_store.HasDockPin)
            context.Add(new CommandContextItem(new DockSelectionCommand(_store, null)) { Title = "Follow sort order" });
        body.MoreCommands = context.ToArray();
        var items = new List<IListItem> { body };
        if (tasks.Count >= 2 && actionable)
            items.Add(new ListItem(new MoveDockCommand(_store, -1) { Name = "" }) { Title = "", Icon = new IconInfo("\uE76B") });
        if (view.ShowComplete && next is not null)
            items.Add(new ListItem(new CompleteTaskCommand(_store, next, CommandResult.Dismiss()) { Name = "" }) { Title = "", Icon = new IconInfo("\uE73E") });
        if (tasks.Count >= 2 && actionable)
            items.Add(new ListItem(new MoveDockCommand(_store, 1) { Name = "" }) { Title = "", Icon = new IconInfo("\uE76C") });
        // The toolkit updates its backing list and raises ItemsChanged; ListItem setters raise PropChanged.
        Items = items.ToArray();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _store.Changed -= StoreChanged;
            _timer.Dispose();
        }
        GC.SuppressFinalize(this);
    }
}

internal sealed partial class DockBodyItem(ICommand command, SettingsManager settings) : ListItem(command), IExtendedAttributesProvider
{
    // CommandItem.GetProperties() is virtual+final in the 0.11 toolkit, so it cannot be overridden;
    // re-implementing the interface on the derived type is the only way to contribute attributes.
    IDictionary<string, object> IExtendedAttributesProvider.GetProperties()
    {
        var properties = base.GetProperties() is { } existing
            ? new Dictionary<string, object>(existing) : new Dictionary<string, object>();
        if (settings.DockLabelWidth is { } width)
        {
            properties["Microsoft.CommandPalette.Dock.MaxLabelWidth"] = width;
            properties["Microsoft.CommandPalette.Dock.MinLabelWidth"] = width;
        }
        return properties;
    }
}
