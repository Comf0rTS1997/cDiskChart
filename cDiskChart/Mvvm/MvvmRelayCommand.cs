using System.Windows.Input;

namespace cDiskChart.Mvvm;

public sealed class MvvmRelayCommand : ICommand
{
    private readonly Action<object?> execute;
    private readonly Predicate<object?> canExecute;

    public MvvmRelayCommand(Action execute)
        : this(_ => execute(), _ => true)
    {
    }

    public MvvmRelayCommand(Action execute, Func<bool> canExecute)
        : this(_ => execute(), _ => canExecute())
    {
    }

    public MvvmRelayCommand(Action<object?> execute, Predicate<object?> canExecute)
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
        return canExecute(parameter);
    }

    public void Execute(object? parameter)
    {
        execute(parameter);
    }
}
