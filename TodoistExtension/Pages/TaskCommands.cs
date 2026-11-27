using System;
using System.Threading.Tasks;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;
using Microsoft.Win32;

namespace TodoistExtension;

// Every command gets a Name: the host labels its footer (Enter / Ctrl+Enter) from Command.Name and skips
// unnamed commands, which is how Ctrl+Enter ended up on the built-in "Copy" in the first Windows 11 test.
// Icon-only Dock buttons clear the name again with an object initializer.
internal sealed partial class CompleteTaskCommand : InvokableCommand
{
    private readonly TaskStore store;
    private readonly TodoistTask task;
    private readonly ICommandResult? after;

    public CompleteTaskCommand(TaskStore store, TodoistTask task, ICommandResult? after = null)
    {
        (this.store, this.task, this.after) = (store, task, after);
        Name = "Complete";
    }

    public override ICommandResult Invoke()
    {
        return TaskCommandRunner.Run(() => store.CompleteAsync(task), store, ActionMessages.Completed(task), after);
    }
}

internal sealed partial class PostponeTaskCommand : InvokableCommand
{
    private readonly TaskStore store;
    private readonly TodoistTask task;
    private readonly PostponeTarget target;
    private readonly ICommandResult? after;

    public PostponeTaskCommand(TaskStore store, TodoistTask task, PostponeTarget target, ICommandResult? after = null)
    {
        (this.store, this.task, this.target, this.after) = (store, task, target, after);
        Name = PostponeRequest.Label(target, DateOnly.FromDateTime(DateTime.Now));
    }

    public override ICommandResult Invoke()
    {
        return TaskCommandRunner.Run(() => store.PostponeAsync(task, target), store, ActionMessages.Postponed(target), after);
    }
}

internal sealed partial class DockSelectionCommand : InvokableCommand
{
    private readonly TaskStore store;
    private readonly TodoistTask? task;

    public DockSelectionCommand(TaskStore store, TodoistTask? task)
    {
        (this.store, this.task) = (store, task);
        Name = task is null ? "Follow sort order" : "Show in Dock";
    }

    public override ICommandResult Invoke()
    {
        if (task is null) store.ClearDockTask();
        else store.SetDockTask(task);
        return CommandResult.ShowToast(new ToastArgs { Message = task is null ? "Following sort order" : "Shown in Dock", Result = CommandResult.KeepOpen() });
    }
}

internal sealed partial class MoveDockCommand : InvokableCommand
{
    private readonly TaskStore store;
    private readonly int delta;

    public MoveDockCommand(TaskStore store, int delta)
    {
        (this.store, this.delta) = (store, delta);
        Name = delta < 0 ? "Previous task" : "Next task";
    }

    public override ICommandResult Invoke()
    {
        store.MoveDock(delta);
        return CommandResult.Dismiss();
    }
}

internal sealed partial class UseProjectInDockCommand : InvokableCommand
{
    private readonly TaskStore _store;
    private readonly string _projectId;
    private readonly string _projectName;

    public UseProjectInDockCommand(TaskStore store, string projectId, string projectName)
    {
        (_store, _projectId, _projectName) = (store, projectId, projectName);
        Name = "Use in Dock";
    }

    public override ICommandResult Invoke()
    {
        _store.SetDockSource(_projectId, _projectName);
        return CommandResult.ShowToast(new ToastArgs { Message = "Dock: " + _projectName, Result = CommandResult.KeepOpen() });
    }
}

internal sealed partial class BackToTodayCommand : InvokableCommand
{
    private readonly TaskStore _store;

    public BackToTodayCommand(TaskStore store)
    {
        _store = store;
        Name = "Back to Today";
    }

    public override ICommandResult Invoke()
    {
        _store.SetDockSource(null, null);
        return CommandResult.KeepOpen();
    }
}

internal static class TaskCommandRunner
{
    internal static CommandResult Run(Func<Task<bool>> action, TaskStore store, string success, ICommandResult? after)
    {
        try
        {
            var done = Task.Run(action).WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();
            return CommandResult.ShowToast(new ToastArgs
            {
                Message = done ? success : ActionMessages.Failed(store.ErrorMessage),
                Result = after ?? CommandResult.KeepOpen(),
            });
        }
        catch (Exception ex)
        {
            return CommandResult.ShowToast(new ToastArgs
            {
                Message = ActionMessages.Failed(ex is TimeoutException ? "Request timed out." : ex.Message),
                Result = after ?? CommandResult.KeepOpen(),
            });
        }
    }
}

internal sealed partial class OpenTaskCommand : InvokableCommand
{
    private readonly TodoistTask task;

    public OpenTaskCommand(TodoistTask task)
    {
        this.task = task;
        Name = "Open in Todoist";
    }

    public override ICommandResult Invoke()
    {
        try
        {
            var url = TaskText.WebUrl(task.Id);
            try
            {
                using var key = Registry.ClassesRoot.OpenSubKey("todoist");
                if (key is not null) url = TaskText.AppUrl(task.Id);
            }
            catch (Exception) { } // Registry access can be denied; the browser remains available.
            return ShellHelpers.OpenInShell(url) ? CommandResult.Dismiss() : CommandResult.ShowToast("Failed to open task");
        }
        catch (Exception ex) { return CommandResult.ShowToast("Failed: " + ex.Message); }
    }
}

internal sealed partial class RefreshTasksCommand : InvokableCommand
{
    private readonly TaskStore store;

    public RefreshTasksCommand(TaskStore store)
    {
        this.store = store;
        Name = "Retry";
    }

    public override ICommandResult Invoke()
    {
        try
        {
            Task.Run(() => store.RefreshAsync(true)).WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();
            return store.Status is StoreStatus.Error or StoreStatus.Unauthorized
                ? CommandResult.ShowToast(new ToastArgs { Message = ActionMessages.Failed(store.ErrorMessage), Result = CommandResult.KeepOpen() })
                : CommandResult.KeepOpen();
        }
        catch (Exception ex)
        {
            return CommandResult.ShowToast(new ToastArgs
            {
                Message = ActionMessages.Failed(ex is TimeoutException ? "Request timed out." : ex.Message),
                Result = CommandResult.KeepOpen(),
            });
        }
    }
}
