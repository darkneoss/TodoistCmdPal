using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace TodoistExtension;

internal sealed partial class AddTaskCommand : InvokableCommand
{
    private readonly TaskStore _store;
    private readonly string _text;
    private readonly Action<string, TodoistTask?, string?>? _finished;
    private int _running;

    public AddTaskCommand(TaskStore store, string text, Action<string, TodoistTask?, string?>? finished = null)
    {
        _store = store;
        _text = text.Trim();
        _finished = finished;
        Name = "Add task";
    }

    public override ICommandResult Invoke()
    {
        if (_text.Length == 0 || Interlocked.Exchange(ref _running, 1) != 0) return CommandResult.KeepOpen();
        try
        {
            var task = Task.Run(() => _store.QuickAddAsync(_text))
                .WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();
            var error = task is null ? _store.ErrorMessage ?? "Task could not be added." : null;
            try { _finished?.Invoke(_text, task, error); }
            catch (Exception) { } // A host notification failure must not change the API outcome.
            return CommandResult.ShowToast(new ToastArgs
            {
                Message = task is null ? ActionMessages.Failed(error) : ActionMessages.Added(task),
                Result = task is null ? CommandResult.KeepOpen() : CommandResult.Dismiss(),
            });
        }
        catch (Exception ex)
        {
            var error = ex is TimeoutException ? "Request timed out." : ex.Message;
            try { _finished?.Invoke(_text, null, error); }
            catch (Exception) { }
            return CommandResult.ShowToast(new ToastArgs { Message = ActionMessages.Failed(error), Result = CommandResult.KeepOpen() });
        }
        finally { Interlocked.Exchange(ref _running, 0); }
    }
}
