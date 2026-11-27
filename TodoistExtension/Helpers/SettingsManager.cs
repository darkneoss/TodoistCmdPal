using System.IO;
using System.Collections.Generic;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace TodoistExtension;

internal sealed partial class SettingsManager : JsonSettingsManager
{
    private readonly TextSetting _token = new("api_token", "API token", "Todoist API token from Settings → Integrations → Developer", "");

    private readonly ChoiceSetSetting _sort = new(
        "sort_order", "Sort order", "How Today and the Dock pick the next task",
        [
            new("Todoist order", "todoist"),
            new("Priority", "priority"),
            new("Time", "time"),
        ]);

    private readonly ToggleSetting _today = new("postpone_today", "Reschedule: Today", "", false);
    private readonly ToggleSetting _tomorrow = new("postpone_tomorrow", "Reschedule: Tomorrow", "", true);
    private readonly ToggleSetting _weekend = new("postpone_weekend", "Reschedule: This weekend", "", false);
    private readonly ToggleSetting _nextWeek = new("postpone_nextweek", "Reschedule: Next week", "", true);
    private readonly ChoiceSetSetting _dockWidth = new("dock_label_width", "Dock label width", "Width of the task label in the Dock",
        [new("Default", "default"), new("Wide", "wide"), new("Extra wide", "extra_wide")]);
    public double? DockLabelWidth => _dockWidth.Value switch { "wide" => 260d, "extra_wide" => 400d, _ => null };
    public IReadOnlyList<PostponeTarget> PostponeTargets
    {
        get
        {
            var targets = new List<PostponeTarget>();
            if (_today.Value) targets.Add(PostponeTarget.Today);
            if (_tomorrow.Value) targets.Add(PostponeTarget.Tomorrow);
            if (_weekend.Value) targets.Add(PostponeTarget.ThisWeekend);
            if (_nextWeek.Value) targets.Add(PostponeTarget.NextWeek);
            return targets.ToArray();
        }
    }

    public string Token => (_token.Value ?? string.Empty).Trim();

    public SortOrder Sort => _sort.Value switch
    {
        "priority" => SortOrder.Priority,
        "time" => SortOrder.Time,
        _ => SortOrder.TodoistOrder,
    };

    public SettingsManager()
    {
        var directory = Utilities.BaseSettingsPath("TodoistExtension");
        Directory.CreateDirectory(directory);
        FilePath = Path.Combine(directory, "settings.json");
        _sort.Value = "todoist";
        Settings.Add(_token);
        Settings.Add(_sort);
        _dockWidth.Value = "default";
        Settings.Add(_dockWidth);
        Settings.Add(_today);
        Settings.Add(_tomorrow);
        Settings.Add(_weekend);
        Settings.Add(_nextWeek);
        LoadSettings();
        Settings.SettingsChanged += (_, _) => SaveSettings();
    }
}
