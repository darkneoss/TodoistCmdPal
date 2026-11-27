using System;
using System.Collections.Generic;
using System.Linq;

namespace TodoistExtension;

public static class TaskSorter
{
    public static bool IsOverdue(TodoistTask t, DateOnly today) => t.Due is { } due && due.Date < today;

    public static IReadOnlyList<TodoistTask> Sort(IEnumerable<TodoistTask> tasks, SortOrder order,
        DateOnly today, IReadOnlyList<string> projectOrder)
    {
        int ProjectIndex(string id)
        {
            for (var i = 0; i < projectOrder.Count; i++)
            {
                if (projectOrder[i] == id) return i;
            }
            return int.MaxValue;
        }

        var sorted = tasks.OrderBy(t => IsOverdue(t, today) ? 0 : 1);
        var byMode = order switch
        {
            SortOrder.Priority => sorted.ThenBy(t => t.PriorityLevel)
                .ThenBy(t => t.Due?.DateTime?.TimeOfDay ?? TimeSpan.MaxValue),
            SortOrder.Time => sorted.ThenBy(t => t.Due?.Date ?? DateOnly.MaxValue)
                .ThenBy(t => t.Due?.DateTime?.TimeOfDay ?? TimeSpan.MaxValue)
                .ThenBy(t => t.PriorityLevel),
            _ => sorted,
        };
        return byMode.ThenBy(t => t.DayOrder >= 0 ? 0 : 1)
            .ThenBy(t => t.DayOrder >= 0 ? t.DayOrder : 0)
            .ThenBy(t => ProjectIndex(t.ProjectId)).ThenBy(t => t.ChildOrder).ToArray();
    }
}
