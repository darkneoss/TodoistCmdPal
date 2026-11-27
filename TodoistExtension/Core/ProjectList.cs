using System.Collections.Generic;
using System.Linq;

namespace TodoistExtension;

public static class ProjectList
{
    // OrderBy is stable: preserve the API order within both groups.
    public static IReadOnlyList<TodoistProject> Order(IEnumerable<TodoistProject> projects) =>
        projects.OrderByDescending(project => project.IsInbox).ToArray();
}
