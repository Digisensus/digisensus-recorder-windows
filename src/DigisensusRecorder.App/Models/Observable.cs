using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace DigisensusRecorder.App;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Changed(name);
        return true;
    }

    protected void Changed([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    protected void ChangedAll(params string[] names)
    {
        foreach (var name in names) Changed(name);
    }
}

public sealed class Command(Action run, Func<bool>? allowed = null) : ICommand
{
    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => allowed?.Invoke() ?? true;

    public void Execute(object? parameter) => run();
}
