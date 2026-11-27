using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;
using Windows.System;

namespace TodoistExtension;

internal static class TaskItemFactory
{
    public static ListItem Create(TaskStore store, SettingsManager settings, TodoistTask task, string? projectName)
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var tags = new List<ITag>();
        if (task.PriorityLevel is >= 1 and <= 3) tags.Add(ColoredTag("P" + task.PriorityLevel, PriorityHex(task.PriorityLevel)));
        if (TaskSorter.IsOverdue(task, today)) tags.Add(ColoredTag("Overdue", "#D1453B"));
        if (task.Due?.DateTime is { } time) tags.Add(new Tag(time.ToString("HH:mm", CultureInfo.InvariantCulture)));
        if (!string.IsNullOrWhiteSpace(projectName)) tags.Add(ColoredTag(projectName, TodoistColors.Hex(store.ProjectColor(task.ProjectId))));
        foreach (var label in task.Labels) tags.Add(new Tag(label));
        var context = Actions(store, settings, task, CommandResult.KeepOpen());
        context.Add(new CommandContextItem(new DockSelectionCommand(store, task)) { Title = "Show in Dock" });
        context.Add(new CommandContextItem(new OpenUrlCommand(TaskText.WebUrl(task.Id))) { Title = "Open in browser" });
        return new ListItem(new OpenTaskCommand(task))
        {
            Title = task.Content,
            Subtitle = TaskText.Subtitle(task, null, today),
            Tags = tags.ToArray(),
            Icon = PriorityIcon(task.PriorityLevel),
            MoreCommands = context.ToArray(),
        };
    }

    internal static List<IContextItem> Actions(TaskStore store, SettingsManager settings, TodoistTask task, ICommandResult after)
    {
        var context = new List<IContextItem>
        {
            new CommandContextItem(new CompleteTaskCommand(store, task, after))
            {
                Title = "Complete",
                RequestedShortcut = KeyChordHelpers.FromModifiers(ctrl: true, vkey: VirtualKey.Enter),
            },
        };
        var today = DateOnly.FromDateTime(DateTime.Now);
        foreach (var target in settings.PostponeTargets)
            if (PostponeRequest.Offer(task, target, today))
                context.Add(new CommandContextItem(new PostponeTaskCommand(store, task, target, after)) { Title = PostponeRequest.Label(target, today) });
        return context;
    }

    internal static string PriorityHex(int priority) => priority switch { 1 => "#D1453B", 2 => "#EB8909", 3 => "#246FE0", _ => "#999999" };
    internal static IconInfo PriorityIcon(int priority) => IconHelpers.FromRelativePath("Assets\\priority-p" + (priority is >= 1 and <= 4 ? priority : 4) + ".png");
    internal static IconInfo ProjectIcon(string? color) => IconHelpers.FromRelativePath("Assets\\project-" + TodoistColors.Hex(color)[1..] + ".png");
    internal static Tag ColoredTag(string text, string hex)
    {
        var r = byte.Parse(hex.AsSpan(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        var g = byte.Parse(hex.AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        var b = byte.Parse(hex.AsSpan(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return new Tag(text) { Foreground = ColorHelpers.FromRgb(r, g, b), Background = ColorHelpers.FromArgb(32, r, g, b) };
    }
}
