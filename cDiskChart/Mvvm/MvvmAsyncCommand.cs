using System.Runtime.ExceptionServices;
using System.Windows.Input;

namespace cDiskChart.Mvvm;

public sealed class MvvmAsyncCommand : ICommand
{
    private readonly Func<object?, Task> execute;
    private readonly Predicate<object?> canExecute;
    private bool isRunning;
    private Task lastRun = Task.CompletedTask;

    public MvvmAsyncCommand(Func<Task> execute)
        : this(_ => execute(), _ => true)
    {
    }

    public MvvmAsyncCommand(Func<Task> execute, Func<bool> canExecute)
        : this(_ => execute(), _ => canExecute())
    {
    }

    public MvvmAsyncCommand(Func<object?, Task> execute, Predicate<object?> canExecute)
    {
        this.execute = execute;
        this.canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged
    {
        add
        {
            CommandManager.RequerySuggested += value;
        }

        remove
        {
            CommandManager.RequerySuggested -= value;
        }
    }

    /// <summary>Completes only once the command is enabled again, so callers can execute the next one.</summary>
    internal Task LastRun => lastRun;

    public bool CanExecute(object? parameter)
    {
        return !isRunning && canExecute(parameter);
    }

    public void Execute(object? parameter)
    {
        if (!CanExecute(parameter))
        {
            return;
        }

        lastRun = RunAsync(parameter, SynchronizationContext.Current);
    }

    private async Task RunAsync(object? parameter, SynchronizationContext? context)
    {
        isRunning = true;
        CommandManager.InvalidateRequerySuggested();
        try
        {
            await execute(parameter);
        }
        catch (Exception ex)
        {
            // Re-raised where a handler sees it instead of being lost in the discarded task.
            MvvmTaskExtensions.Surface(ExceptionDispatchInfo.Capture(ex), context);
        }
        finally
        {
            isRunning = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }
}
