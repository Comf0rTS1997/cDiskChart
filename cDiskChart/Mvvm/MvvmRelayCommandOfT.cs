using System.Windows.Input;

namespace cDiskChart.Mvvm;

public sealed class MvvmRelayCommand<T> : ICommand
    where T : class
{
    private readonly Action<T> execute;
    private readonly Predicate<T> canExecute;

    public MvvmRelayCommand(Action<T> execute)
        : this(execute, _ => true)
    {
    }

    public MvvmRelayCommand(Action<T> execute, Predicate<T> canExecute)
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

    public bool CanExecute(object? parameter)
    {
        return parameter is T typed && canExecute(typed);
    }

    public void Execute(object? parameter)
    {
        if (parameter is not T typed)
        {
            return;
        }

        if (!canExecute(typed))
        {
            return;
        }

        execute(typed);
    }
}
