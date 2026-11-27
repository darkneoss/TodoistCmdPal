using System.Collections.Generic;

namespace TodoistExtension;

public static class AddTaskView
{
    public static IReadOnlyList<(string Title, string Kind)> Items(string text, bool hasToken)
    {
        if (!hasToken) return new[] { ("Set your Todoist API token", "settings") };
        var trimmed = text.Trim();
        if (trimmed.Length > 0) return new[] { ("Add: " + trimmed, "add") };
        return new[]
        {
            ("dates: tomorrow 10am, every monday", "help"),
            ("p1–p4", "help"),
            ("#Project (use #My\\ Project for spaces), @label (existing labels only)", "help"),
        };
    }
}
