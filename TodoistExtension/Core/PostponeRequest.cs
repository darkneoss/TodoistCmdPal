using System;
using System.Globalization;

namespace TodoistExtension;

public enum PostponeTarget { Today, Tomorrow, ThisWeekend, NextWeek }

public static class PostponeRequest
{
    public static bool CanPostpone(TodoistTask task) => task.Due?.IsRecurring != true;
    public static bool Offer(TodoistTask task, PostponeTarget target, DateOnly today) =>
        CanPostpone(task) && task.Due?.Date != TargetDate(target, today);

    public static DateOnly TargetDate(PostponeTarget target, DateOnly today) => target switch
    {
        PostponeTarget.Today => today,
        PostponeTarget.Tomorrow => today.AddDays(1),
        PostponeTarget.ThisWeekend => today.AddDays(((int)DayOfWeek.Saturday - (int)today.DayOfWeek + 6) % 7 + 1),
        PostponeTarget.NextWeek => today.AddDays(((int)DayOfWeek.Monday - (int)today.DayOfWeek + 6) % 7 + 1),
        _ => throw new ArgumentOutOfRangeException(nameof(target)),
    };

    public static string? Body(TodoistTask task, PostponeTarget target, DateOnly today) => Body(task, target, today, TimeZoneInfo.Local);
    public static string? Body(TodoistTask task, PostponeTarget target, DateOnly today, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        if (!CanPostpone(task)) return null;
        var date = TargetDate(target, today);
        if (task.Due?.DateTime is not { } time)
            return TodoistJson.StringBody("due_date", date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        var local = date.ToDateTime(TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(time, zone).DateTime), DateTimeKind.Unspecified);
        // TimeZoneInfo rejects DST gaps. Use its offset change to advance by the gap
        // before converting the adjusted wall time, preserving minutes within the gap.
        if (zone.IsInvalidTime(local))
        {
            var before = local;
            var after = local;
            while (zone.IsInvalidTime(before)) before = before.AddMinutes(-1);
            while (zone.IsInvalidTime(after)) after = after.AddMinutes(1);
            local = local.Add(zone.GetUtcOffset(after) - zone.GetUtcOffset(before));
        }
        return TodoistJson.StringBody("due_datetime", TimeZoneInfo.ConvertTimeToUtc(local, zone).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
    }

    public static string Label(PostponeTarget target, DateOnly today)
    {
        var name = target switch
        {
            PostponeTarget.Today => "Today", PostponeTarget.Tomorrow => "Tomorrow",
            PostponeTarget.ThisWeekend => "This weekend", PostponeTarget.NextWeek => "Next week",
            _ => throw new ArgumentOutOfRangeException(nameof(target)),
        };
        return name + " · " + TargetDate(target, today).ToString(target == PostponeTarget.NextWeek ? "ddd d MMM" : "ddd", CultureInfo.InvariantCulture);
    }
}
