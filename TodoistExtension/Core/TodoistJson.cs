using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace TodoistExtension;

public static class TodoistJson
{
    public static (IReadOnlyList<TodoistTask> Tasks, string? NextCursor) ParseTaskPage(string json, TimeZoneInfo zone)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        return (root.GetProperty("results").EnumerateArray().Select(e => ParseTask(e, zone)).ToArray(), Cursor(root));
    }

    public static TodoistTask ParseTask(JsonElement e, TimeZoneInfo zone) => new(
        Text(e, "id"), Text(e, "content"), Text(e, "description"), Text(e, "project_id"),
        Number(e, "priority", 1),
        e.TryGetProperty("labels", out var labels) ? labels.ValueKind == JsonValueKind.Array ? labels.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString() ?? "").ToArray() : Array.Empty<string>() : Array.Empty<string>(),
        e.TryGetProperty("due", out var due) && due.ValueKind == JsonValueKind.Object ? ParseDue(due, zone) : null,
        Number(e, "day_order"), Number(e, "child_order"));

    public static TodoistDue ParseDue(JsonElement e, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var value = e.GetProperty("date").GetString() ?? throw new JsonException("Missing due date.");
        DateOnly date;
        DateTimeOffset? time = null;
        if (DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
        {
            return new(date, null, Text(e, "string"), Recurring(e));
        }

        if (value.EndsWith('Z') || (value.Length > 19 && (value[19] == '+' || value[19] == '-')))
        {
            time = TimeZoneInfo.ConvertTime(DateTimeOffset.Parse(value, CultureInfo.InvariantCulture), zone);
        }
        else
        {
            var floating = DateTime.SpecifyKind(DateTime.Parse(value, CultureInfo.InvariantCulture), DateTimeKind.Unspecified);
            time = new DateTimeOffset(floating, zone.GetUtcOffset(floating));
        }

        date = DateOnly.FromDateTime(time.Value.DateTime);
        return new(date, time, Text(e, "string"), Recurring(e));
    }

    public static (IReadOnlyList<TodoistProject> Projects, string? NextCursor) ParseProjectPage(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        return (root.GetProperty("results").EnumerateArray().Select(e => new TodoistProject(Text(e, "id"), Text(e, "name"),
            e.TryGetProperty("inbox_project", out var inbox) && inbox.ValueKind == JsonValueKind.True, Text(e, "color"))).ToArray(), Cursor(root));
    }

    public static string QuickAddBody(string text) => StringBody("text", text);

    internal static string StringBody(string name, string value)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString(name, value);
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static string Text(JsonElement e, string name) => e.TryGetProperty(name, out var value)
        ? value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : value.ValueKind == JsonValueKind.Null ? "" : value.GetRawText()
        : "";
    private static int Number(JsonElement e, string name, int fallback = 0) => e.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetInt32() : fallback;
    private static bool Recurring(JsonElement e) => e.TryGetProperty("is_recurring", out var value) && value.ValueKind == JsonValueKind.True;
    private static string? Cursor(JsonElement e) => e.TryGetProperty("next_cursor", out var value) && value.ValueKind != JsonValueKind.Null ? value.GetString() : null;
}
