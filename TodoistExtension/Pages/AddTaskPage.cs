using System.Linq;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace TodoistExtension;

internal sealed partial class AddTaskPage : DynamicListPage
{
    private readonly TaskStore _store;
    private readonly SettingsManager _settings;
    private readonly object _gate = new();
    private string _text = "";
    private string? _failedText;
    private string? _error;

    public AddTaskPage(TaskStore store, SettingsManager settings)
    {
        _store = store;
        _settings = settings;
        Title = "Add Todoist task";
        Name = "Add task";
        Icon = IconHelpers.FromRelativePath(Icons.Logo);
        PlaceholderText = "e.g. buy cable tomorrow p1 #Work @errand";
        _store.Changed += (_, _) => { IsLoading = _store.Status == StoreStatus.Loading; RaiseItemsChanged(); };
    }

    public override IListItem[] GetItems()
    {
        IsLoading = _store.Status == StoreStatus.Loading;
        if (!string.IsNullOrWhiteSpace(_settings.Token) && _store.Status == StoreStatus.Unauthorized)
            return [new ListItem(_settings.Settings.SettingsPage) { Title = "Invalid API token" }];
        lock (_gate)
        {
            if (!string.IsNullOrWhiteSpace(_settings.Token) && _failedText == _text.Trim() && _error is not null)
                return [new ListItem(new AddTaskCommand(_store, _text.Trim(), Finished)) { Title = "Failed to add task", Subtitle = _error }];
            return AddTaskView.Items(_text, !string.IsNullOrWhiteSpace(_settings.Token)).Select(row =>
            {
                ICommand command = row.Kind switch
                {
                    "settings" => _settings.Settings.SettingsPage,
                    "add" => new AddTaskCommand(_store, _text, Finished),
                    _ => new NoOpCommand(),
                };
                return (IListItem)new ListItem(command) { Title = row.Title };
            }).ToArray();
        }
    }

    public override void UpdateSearchText(string oldSearch, string newSearch)
    {
        lock (_gate) { _text = newSearch; _failedText = null; _error = null; }
        RaiseItemsChanged();
    }

    private void Finished(string text, TodoistTask? task, string? error)
    {
        bool clear;
        lock (_gate)
        {
            clear = task is not null && _text.Trim() == text;
            if (task is null) { _failedText = text; _error = error; }
        }
        if (clear) SearchText = "";
        RaiseItemsChanged();
    }
}
