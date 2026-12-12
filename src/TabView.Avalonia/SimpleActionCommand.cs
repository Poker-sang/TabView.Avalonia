using System;
using System.Windows.Input;

namespace TabView.Avalonia;

internal sealed class SimpleActionCommand(Action<object?> action) : ICommand
{
    public bool CanExecute(object? parameter) => true;

    public void Execute(object? parameter) => action.Invoke(parameter);

    public event EventHandler? CanExecuteChanged { add { } remove { } }
}
