using System;

namespace TodoistExtension;

public static class ActionMessages
{
    public static string Added(TodoistTask task) => "Added: " + task.Content;
    public static string Failed(string? error, string fallback = "Task could not be updated.") =>
        "Failed: " + (string.IsNullOrWhiteSpace(error) ? fallback : error);
    public static string Completed(TodoistTask task) => "Completed: " + task.Content;
    public static string Postponed(PostponeTarget target) => target switch
    {
        PostponeTarget.Today => "Rescheduled to today",
        PostponeTarget.ThisWeekend => "Postponed to this weekend",
        PostponeTarget.Tomorrow => "Postponed to tomorrow",
        PostponeTarget.NextWeek => "Postponed to next week",
        _ => throw new ArgumentOutOfRangeException(nameof(target)),
    };
}
