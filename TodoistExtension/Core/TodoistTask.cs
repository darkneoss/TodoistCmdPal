using System;
using System.Collections.Generic;

namespace TodoistExtension;

public sealed record TodoistDue(DateOnly Date, DateTimeOffset? DateTime, string Text, bool IsRecurring);

public sealed record TodoistTask(string Id, string Content, string Description, string ProjectId,
    int ApiPriority, IReadOnlyList<string> Labels, TodoistDue? Due, int DayOrder, int ChildOrder)
{
    public int PriorityLevel => 5 - ApiPriority;
}

public sealed record TodoistProject(string Id, string Name, bool IsInbox = false, string Color = "");
