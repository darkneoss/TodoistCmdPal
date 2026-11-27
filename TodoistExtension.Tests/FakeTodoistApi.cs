using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace TodoistExtension.Tests;

internal sealed class FakeTodoistApi : ITodoistApi
{
    public IReadOnlyList<TodoistTask> Tasks { get; set; } = Array.Empty<TodoistTask>();
    public IReadOnlyList<TodoistProject> Projects { get; set; } = new[] { new TodoistProject("a", "Work") };
    public IReadOnlyList<TodoistTask> ProjectTasks { get; set; } = Array.Empty<TodoistTask>();
    public int ProjectTaskReads { get; private set; }
    public Exception? ProjectTaskError { get; set; }
    public Func<CancellationToken, Task<IReadOnlyList<TodoistTask>>>? ReadProjectTasks { get; set; }
    public Func<CancellationToken, Task<IReadOnlyList<TodoistTask>>>? Read { get; set; }
    public Func<CancellationToken, Task>? Close { get; set; }
    public Func<CancellationToken, Task>? Postpone { get; set; }
    public Exception? ReadError { get; set; }
    public Exception? ActionError { get; set; }
    public int Reads { get; private set; }
    public int ProjectReads { get; private set; }
    public int Closes { get; private set; }
    public int Postpones { get; private set; }
    public int Adds { get; private set; }
    public CancellationToken LastReadToken { get; private set; }
    public TodoistTask Added { get; set; } = TaskSorterTests.Make("added");

    public Task<IReadOnlyList<TodoistTask>> GetTodayAndOverdueAsync(CancellationToken ct)
    {
        Reads++;
        LastReadToken = ct;
        return ReadError is { } error ? Task.FromException<IReadOnlyList<TodoistTask>>(error)
            : Read?.Invoke(ct) ?? Task.FromResult(Tasks);
    }

    public Task<IReadOnlyList<TodoistProject>> GetProjectsAsync(CancellationToken ct)
    {
        ProjectReads++;
        return Task.FromResult(Projects);
    }

    public Task<IReadOnlyList<TodoistTask>> GetProjectTasksAsync(string projectId, CancellationToken ct)
    {
        ProjectTaskReads++;
        return ProjectTaskError is { } error ? Task.FromException<IReadOnlyList<TodoistTask>>(error)
            : ReadProjectTasks?.Invoke(ct) ?? Task.FromResult<IReadOnlyList<TodoistTask>>(ProjectTasks.Where(t => t.ProjectId == projectId).ToArray());
    }

    public Task CloseAsync(string id, CancellationToken ct)
    {
        Closes++;
        return ActionError is { } error ? Task.FromException(error) : Close?.Invoke(ct) ?? Task.CompletedTask;
    }

    public Task PostponeAsync(TodoistTask task, PostponeTarget target, DateOnly today, CancellationToken ct)
    {
        Postpones++;
        return ActionError is { } error ? Task.FromException(error) : Postpone?.Invoke(ct) ?? Task.CompletedTask;
    }

    public Task<TodoistTask> QuickAddAsync(string text, CancellationToken ct)
    {
        Adds++;
        return ActionError is { } error ? Task.FromException<TodoistTask>(error) : Task.FromResult(Added);
    }
}
