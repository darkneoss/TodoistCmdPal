using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace TodoistExtension;

internal sealed partial class TodayPage : DynamicListPage
{
    private readonly TaskStore _store;
    private readonly SettingsManager _settings;
    private string _search = "";
    private int _refreshing;

    public TodayPage(TaskStore store, SettingsManager settings)
    {
        _store = store;
        _settings = settings;
        Title = "Todoist: Today";
        Name = "Today";
        PlaceholderText = "Filter tasks and labels";
        Icon = IconHelpers.FromRelativePath(Icons.Logo);
        _store.Changed += (_, _) => { IsLoading = _store.Status == StoreStatus.Loading; RaiseItemsChanged(); };
    }

    public override IListItem[] GetItems()
    {
        // GetItems is also called when returning to the page. Avoid cancelling an in-flight refresh.
        if (Interlocked.CompareExchange(ref _refreshing, 1, 0) == 0) _ = RefreshAsync();
        var status = string.IsNullOrWhiteSpace(_settings.Token) ? StoreStatus.NoToken : _store.Status;
        IsLoading = status == StoreStatus.Loading;
        var view = TodayView.Build(status, _store.ErrorMessage, _store.Tasks, _search);
        var items = new List<IListItem>();
        if (view.State is { } state)
        {
            ICommand command = state.Kind switch
            {
                "settings" => _settings.Settings.SettingsPage,
                "retry" => new RefreshTasksCommand(_store),
                _ => new NoOpCommand(),
            };
            items.Add(new ListItem(command) { Title = state.Title, Subtitle = state.Subtitle });
        }
        foreach (var task in view.Tasks)
        {
            var item = TaskItemFactory.Create(_store, _settings, task, _store.ProjectName(task.ProjectId));
            item.Section = TaskSorter.IsOverdue(task, DateOnly.FromDateTime(DateTime.Now)) ? "Overdue" : "Today";
            items.Add(item);
        }
        return items.ToArray();
    }

    public override void UpdateSearchText(string oldSearch, string newSearch)
    {
        _search = newSearch;
        RaiseItemsChanged();
    }

    private async Task RefreshAsync()
    {
        try { await _store.RefreshAsync().ConfigureAwait(false); }
        catch (Exception) { } // Detached page refreshes must never escape into the host.
        finally { Interlocked.Exchange(ref _refreshing, 0); }
    }
}
