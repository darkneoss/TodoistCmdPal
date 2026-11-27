using System;
using System.Collections.Generic;
using System.Linq;

namespace TodoistExtension;

public sealed record TodayStateRow(string Kind, string Title, string Subtitle = "");
public sealed record TodayViewResult(TodayStateRow? State, IReadOnlyList<TodoistTask> Tasks);

public static class TodayView
{
    public static TodayViewResult Build(StoreStatus status, string? error, IReadOnlyList<TodoistTask> tasks, string search)
    {
        if (status == StoreStatus.NoToken)
            return new(new("settings", "Set your Todoist API token"), Array.Empty<TodoistTask>());
        if (status == StoreStatus.Unauthorized)
            return new(new("settings", "Invalid API token"), Array.Empty<TodoistTask>());
        var query = search.Trim();
        var filtered = tasks.Where(t => query.Length == 0 || t.Content.Contains(query, StringComparison.OrdinalIgnoreCase)
            || t.Labels.Any(label => label.Contains(query, StringComparison.OrdinalIgnoreCase))).ToArray();
        TodayStateRow? state = status switch
        {
            StoreStatus.Error => new("retry", "Couldn't reach Todoist", error ?? ""),
            StoreStatus.Loading when tasks.Count == 0 => new("loading", "Loading Todoist…"),
            _ when tasks.Count == 0 => new("empty", "All done for today 🎉"),
            _ when filtered.Length == 0 => new("empty", "No matching tasks"),
            _ => null,
        };
        return new(state, filtered);
    }

    public static IReadOnlyList<string> Commands(TodoistTask task, DateOnly today)
    {
        var commands = new List<string> { "Complete" };
        foreach (var target in new[] { PostponeTarget.Tomorrow, PostponeTarget.NextWeek })
            if (PostponeRequest.Offer(task, target, today)) commands.Add(PostponeRequest.Label(target, today));
        commands.Add("Show in Dock");
        commands.Add("Open in browser");
        return commands.ToArray();
    }
}
