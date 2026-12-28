using System.Windows.Input;

namespace MicroSugar.Mxui.Composition.Commands;

/// <summary>
/// Base of <see cref="DelegateCommand"/> (Prism 8: <c>Prism.Commands.DelegateCommandBase</c>), without
/// <c>ObservesProperty</c>/<c>ObservesCanExecute</c> (they parse expression trees). Call
/// <see cref="RaiseCanExecuteChanged"/> instead, or move to CommunityToolkit.Mvvm's <c>RelayCommand</c>.
/// <see cref="CanExecuteChanged"/> is raised on the synchronization context the command was created on.
/// </summary>
public abstract class DelegateCommandBase : ICommand
{
    private readonly SynchronizationContext? _synchronizationContext = SynchronizationContext.Current;
    private bool _isActive;

    public virtual event EventHandler? CanExecuteChanged;

    /// <summary>Prism's <c>IActiveAware</c> flag; informational only.</summary>
    public bool IsActive
    {
        get => _isActive;
        set
        {
            if (_isActive == value) return;
            _isActive = value;
            IsActiveChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? IsActiveChanged;

    public void RaiseCanExecuteChanged() => OnCanExecuteChanged();

    protected virtual void OnCanExecuteChanged()
    {
        var handler = CanExecuteChanged;
        if (handler is null) return;
        if (_synchronizationContext is not null && _synchronizationContext != SynchronizationContext.Current)
            _synchronizationContext.Post(_ => handler(this, EventArgs.Empty), null);
        else
            handler(this, EventArgs.Empty);
    }

    bool ICommand.CanExecute(object? parameter) => CanExecuteCore(parameter);
    void ICommand.Execute(object? parameter) => ExecuteCore(parameter);

    protected abstract bool CanExecuteCore(object? parameter);
    protected abstract void ExecuteCore(object? parameter);
}

/// <summary>Prism 8: <c>Prism.Commands.DelegateCommand</c>.</summary>
public class DelegateCommand : DelegateCommandBase
{
    private readonly Action _executeMethod;
    private readonly Func<bool> _canExecuteMethod;

    public DelegateCommand(Action executeMethod) : this(executeMethod, static () => true) { }

    public DelegateCommand(Action executeMethod, Func<bool> canExecuteMethod)
    {
        _executeMethod = executeMethod ?? throw new ArgumentNullException(nameof(executeMethod));
        _canExecuteMethod = canExecuteMethod ?? throw new ArgumentNullException(nameof(canExecuteMethod));
    }

    public void Execute() => _executeMethod();
    public bool CanExecute() => _canExecuteMethod();

    protected override void ExecuteCore(object? parameter) => Execute();
    protected override bool CanExecuteCore(object? parameter) => CanExecute();
}

/// <summary>Prism 8: <c>Prism.Commands.DelegateCommand&lt;T&gt;</c>.</summary>
public class DelegateCommand<T> : DelegateCommandBase
{
    private readonly Action<T> _executeMethod;
    private readonly Func<T, bool> _canExecuteMethod;

    public DelegateCommand(Action<T> executeMethod) : this(executeMethod, static _ => true) { }

    public DelegateCommand(Action<T> executeMethod, Func<T, bool> canExecuteMethod)
    {
        _executeMethod = executeMethod ?? throw new ArgumentNullException(nameof(executeMethod));
        _canExecuteMethod = canExecuteMethod ?? throw new ArgumentNullException(nameof(canExecuteMethod));
    }

    public void Execute(T parameter) => _executeMethod(parameter);
    public bool CanExecute(T parameter) => _canExecuteMethod(parameter);

    protected override void ExecuteCore(object? parameter) => Execute(Cast(parameter));
    protected override bool CanExecuteCore(object? parameter) => CanExecute(Cast(parameter));

    private static T Cast(object? parameter) => parameter is T typed ? typed : default!;
}
