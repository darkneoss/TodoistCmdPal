using System;
using System.Collections.Generic;
using System.Globalization;

namespace TodoistExtension;

public static class TaskText
{
    public static string Subtitle(TodoistTask t, string? projectName, DateOnly today)
    {
        var parts = new List<string>();
        // Overdue is shown as a colored tag.
        if (!string.IsNullOrWhiteSpace(projectName)) parts.Add(projectName);
        if (t.Due is { } due)
        {
            // Timed tasks get a separate HH:mm tag; use a date rather than the natural
            // language due string, which may itself contain the time.
            if (due.DateTime is not null) parts.Add(due.Date.ToString("ddd d MMM", CultureInfo.InvariantCulture));
            else if (!string.IsNullOrWhiteSpace(due.Text)) parts.Add(due.Text);
        }
        return string.Join(" · ", parts);
    }

    public static string WebUrl(string id) => "https://app.todoist.com/app/task/" + Uri.EscapeDataString(id);
    public static string AppUrl(string id) => "todoist://task?id=" + Uri.EscapeDataString(id);
}
