using System;
using System.IO;
using System.Text.Json;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace TodoistExtension;

public partial class TodoistExtensionCommandsProvider : CommandProvider
{
    private readonly ICommandItem[] _commands;
    private readonly SettingsManager _settings = new();
    private readonly TaskStore _store;
    private readonly TodayPage _todayPage;
    private readonly ProjectTasksPage _inboxPage;
    private readonly ProjectsPage _projectsPage;
    private readonly ICommandItem[] _bands;
    private readonly NextTaskBand? _band;

    public TodoistExtensionCommandsProvider()
    {
        DisplayName = "Todoist";
        Icon = IconHelpers.FromRelativePath(Icons.Logo);
        _store = new TaskStore(TodoistClient.Create(() => _settings.Token), () => _settings.Token,
            () => _settings.Sort, TimeProvider.System, TimeZoneInfo.Local, loadDock: LoadPin, saveDock: SavePin);
        _settings.Settings.SettingsChanged += (_, _) => _store.Invalidate();
        // The SDK resolves a pinned top-level command through its Command.Id.
        _todayPage = new TodayPage(_store, _settings) { Id = NextTaskBand.BandId };
        _inboxPage = new ProjectTasksPage(_store, _settings, inbox: true);
        _projectsPage = new ProjectsPage(_store, _settings);
        _commands =
        [
            new CommandItem(new AddTaskPage(_store, _settings))
            {
                Title = "Add Todoist task",
                MoreCommands = [new CommandContextItem(_settings.Settings.SettingsPage)],
            },
            new CommandItem(_todayPage) { Title = "Todoist: Today" },
            new CommandItem(_inboxPage) { Title = "Todoist: Inbox" },
            new CommandItem(_projectsPage) { Title = "Todoist: Projects" },
            new CommandItem(new OpenUrlCommand("https://app.todoist.com"))
            {
                Title = "Open Todoist",
            },
        ];
        Settings = _settings.Settings;
        try
        {
            _band = new NextTaskBand(_store, _settings, _todayPage);
            _bands = [_band];
        }
        catch (Exception)
        {
            _bands = [];
        }
        _ = _store.RefreshAsync();
        _store.Start();
    }

    private static string PinPath => Path.Combine(Utilities.BaseSettingsPath("TodoistExtension"), "dock.json");
    private static DockState? LoadPin()
    {
        if (!File.Exists(PinPath)) return null;
        return DockState.FromJson(File.ReadAllText(PinPath));
    }
    private static void SavePin(DockState state)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PinPath)!);
        using var stream = File.Create(PinPath);
        using var writer = new Utf8JsonWriter(stream);
        writer.WriteStartObject();
        writer.WriteString("pin", state.Pin);
        writer.WriteString("sourceProjectId", state.SourceProjectId);
        writer.WriteString("sourceProjectName", state.SourceProjectName);
        writer.WriteEndObject();
    }

    public override ICommandItem[] TopLevelCommands() => _commands;

    public override ICommandItem[] GetDockBands() => _bands;

    public override ICommandItem? GetCommandItem(string id) =>
        id == NextTaskBand.BandId ? _band : base.GetCommandItem(id);

    public override void Dispose()
    {
        _band?.Dispose();
        _inboxPage.Dispose();
        _projectsPage.Dispose();
        _store.Dispose();
        GC.SuppressFinalize(this);
        base.Dispose();
    }
}
