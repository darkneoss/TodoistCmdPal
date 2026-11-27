namespace TodoistExtension;

public static class BandView
{
    public static (string Title, string Subtitle, bool ShowComplete) For(
        StoreStatus status, TodoistTask? dockTask, int overdue, int today,
        string? sourceName = null, int sourceCount = 0) => status switch
    {
        StoreStatus.NoToken => ("Set Todoist token", "", false),
        StoreStatus.Unauthorized => ("Invalid Todoist token", "", false),
        StoreStatus.Error => ("Todoist: offline", "", false),
        StoreStatus.Loading when dockTask is null => ("Todoist", "Loading…", false),
        _ when sourceName is not null => (dockTask?.Content ?? $"No tasks in {sourceName}",
            $"{sourceName} · {sourceCount} {(sourceCount == 1 ? "task" : "tasks")}", dockTask is not null),
        _ when dockTask is null => ("All done for today", "", false),
        _ => (dockTask.Content, overdue > 0 ? $"{overdue} overdue · {today} today" : $"{today} today", true),
    };
}
