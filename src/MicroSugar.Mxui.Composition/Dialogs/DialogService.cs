using System.ComponentModel;
using MicroSugar.Mxui.Composition.Ioc;

namespace MicroSugar.Mxui.Composition.Services.Dialogs;

/// <summary>
/// Prism 8 <c>DialogService</c> semantics on top of <see cref="IDialogWindow"/>:
/// create window → create view + view model → <see cref="IDialogAware.OnDialogOpened"/> → show;
/// <see cref="IDialogAware.RequestClose"/> sets the result and closes; closing asks
/// <see cref="IDialogAware.CanCloseDialog"/> or the optional <see cref="IDialogAwareAsync.CanCloseDialogAsync"/>; after close <see cref="IDialogAware.OnDialogClosed"/> runs,
/// then the callback receives the result (<see cref="ButtonResult.None"/> when none was set).
/// <para>
/// Window choice: the <c>windowName</c> argument, else the dialog's registered window name, else the
/// default (unnamed) <see cref="IDialogWindow"/> registration.
/// </para>
/// </summary>
public class DialogService : IDialogService
{
    private readonly IContainerProvider _container;
    private readonly ViewRegistry _views;
    private readonly IViewModelBinder _binder;
    private readonly SynchronizationContext? _uiContext;

    public DialogService(IContainerProvider container, ViewRegistry views, IViewModelBinder binder)
        : this(container, views, binder, null) { }

    /// <summary>Creates a dialog service with an optional context that queues work on the dialog's UI thread.</summary>
    public DialogService(IContainerProvider container, ViewRegistry views, IViewModelBinder binder, SynchronizationContext? uiContext)
    {
        _container = container ?? throw new ArgumentNullException(nameof(container));
        _views = views ?? throw new ArgumentNullException(nameof(views));
        _binder = binder ?? throw new ArgumentNullException(nameof(binder));
        _uiContext = uiContext;
    }

    public void Show(string name, IDialogParameters? parameters, Action<IDialogResult>? callback)
        => ShowDialogInternal(name, parameters, callback, false, null);

    public void Show(string name, IDialogParameters? parameters, Action<IDialogResult>? callback, string? windowName)
        => ShowDialogInternal(name, parameters, callback, false, windowName);

    public void ShowDialog(string name, IDialogParameters? parameters, Action<IDialogResult>? callback)
        => ShowDialogInternal(name, parameters, callback, true, null);

    public void ShowDialog(string name, IDialogParameters? parameters, Action<IDialogResult>? callback, string? windowName)
        => ShowDialogInternal(name, parameters, callback, true, windowName);

    public virtual void ShowDialogBlocking(string name, IDialogParameters? parameters = null, Action<IDialogResult>? callback = null, string? windowName = null)
        => ShowDialogCore(name, parameters, callback, true, windowName, blocking: true);

    private bool _withoutWaiting;

    /// <summary>Shows a modal dialog for a caller that awaits its result.</summary>
    internal void ShowDialogWithoutWaiting(string name, IDialogParameters? parameters, Action<IDialogResult>? callback, string? windowName)
    {
        _withoutWaiting = true;
        try { ShowDialogInternal(name, parameters, callback, true, windowName); }
        finally { _withoutWaiting = false; }
    }

    protected virtual void ShowDialogInternal(string name, IDialogParameters? parameters, Action<IDialogResult>? callback, bool isModal, string? windowName)
        => ShowDialogCore(name, parameters, callback, isModal, windowName, blocking: false);

    private void ShowDialogCore(string name, IDialogParameters? parameters, Action<IDialogResult>? callback, bool isModal, string? windowName, bool blocking)
    {
        var withoutWaiting = _withoutWaiting; _withoutWaiting = false; // a dialog opened by this one decides for itself
        if (string.IsNullOrEmpty(name)) throw new ArgumentException("A dialog name is required.", nameof(name));
        parameters ??= new DialogParameters();
        if (!_views.TryGet(ViewKind.Dialog, name, out var registration))
            throw new DialogException($"No dialog is registered with the name '{name}'. Register it with RegisterDialog<TView, TViewModel>(\"{name}\").");

        var window = CreateDialogWindow(windowName ?? registration.WindowName);
        var blockingWindow = blocking ? window as IBlockingDialogWindow : null;
        if (blocking && blockingWindow is not { SupportsBlockingDialog: true })
            throw new NotSupportedException("This dialog host does not support blocking dialogs. Use ShowDialogAsync instead.");

        var view = ViewRegistry.CreateView(registration, _container, _binder);
        var dialogAware = MvvmHelpers.GetImplementerFromViewOrViewModel<IDialogAware>(_binder, view)
            ?? throw new DialogException($"The dialog '{name}' must have a view model (or view) implementing IDialogAware.");

        ConfigureDialogWindowEvents(window, dialogAware, callback);
        window.Content = view;
        window.DataContext = dialogAware;
        window.Title = dialogAware.Title;

        dialogAware.OnDialogOpened(parameters);

        if (blockingWindow is not null) blockingWindow.ShowDialogBlocking();
        else if (isModal && withoutWaiting && window is INonBlockingDialogWindow nonBlocking) nonBlocking.ShowDialogWithoutWaiting();
        else if (isModal) window.ShowDialog();
        else window.Show();
    }

    /// <summary>Resolves the named dialog window, or the default one when <paramref name="windowName"/> is empty.</summary>
    protected virtual IDialogWindow CreateDialogWindow(string? windowName)
    {
        try
        {
            return string.IsNullOrEmpty(windowName)
                ? _container.Resolve<IDialogWindow>()
                : _container.Resolve<IDialogWindow>(windowName!);
        }
        catch (ContainerResolutionException error)
        {
            throw new DialogException(string.IsNullOrEmpty(windowName)
                ? "No default dialog window is registered. Register one with RegisterDialogWindow<TWindow>()."
                : $"No dialog window is registered with the name '{windowName}'. Register it with RegisterDialogWindow<TWindow>(\"{windowName}\").", error);
        }
    }

    protected virtual void ConfigureDialogWindowEvents(IDialogWindow window, IDialogAware dialogAware, Action<IDialogResult>? callback)
    {
        void RequestCloseHandler(IDialogResult result)
        {
            window.Result = result;
            window.Close();
        }

        void ClosingHandler(object? sender, CancelEventArgs e)
        {
            if (!dialogAware.CanCloseDialog()) e.Cancel = true;
        }

        void TitleChangedHandler(object? sender, PropertyChangedEventArgs e)
        {
            if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(IDialogAware.Title))
                window.Title = dialogAware.Title;
        }

        var notifier = dialogAware as INotifyPropertyChanged;
        Action<IDialogResult> requestClose = RequestCloseHandler;
        EventHandler<CancelEventArgs> closing = ClosingHandler;
        DialogCloseConfirmation? confirmation = null;
        if (dialogAware is IDialogAwareAsync asyncDialogAware)
        {
            var context = _uiContext ?? SynchronizationContext.Current;
            if (context is null || context.GetType() == typeof(SynchronizationContext))
                throw new DialogException("An asynchronous close guard requires a synchronization context that queues work on the dialog's UI thread.");

            confirmation = new DialogCloseConfirmation(window, asyncDialogAware, context);
            requestClose = confirmation.RequestClose;
            closing = confirmation.OnClosing;
        }

        void ClosedHandler(object? sender, EventArgs e)
        {
            confirmation?.OnClosed();
            window.Closing -= closing;
            window.Closed -= ClosedHandler;
            dialogAware.RequestClose -= requestClose;
            if (notifier is not null) notifier.PropertyChanged -= TitleChangedHandler;

            dialogAware.OnDialogClosed();
            window.Result ??= new DialogResult();
            callback?.Invoke(window.Result);

            window.DataContext = null;
            window.Content = null;
        }

        dialogAware.RequestClose += requestClose;
        window.Closing += closing;
        window.Closed += ClosedHandler;
        if (notifier is not null) notifier.PropertyChanged += TitleChangedHandler;
    }
}

/// <summary>Convenience overloads (Prism 8: <c>IDialogServiceExtensions</c>) plus awaitable variants.</summary>
public static class IDialogServiceExtensions
{
    public static void Show(this IDialogService dialogService, string name) => dialogService.Show(name, new DialogParameters(), null);

    public static void Show(this IDialogService dialogService, string name, Action<IDialogResult>? callback) => dialogService.Show(name, new DialogParameters(), callback);

    public static void ShowDialog(this IDialogService dialogService, string name) => dialogService.ShowDialog(name, new DialogParameters(), null);

    public static void ShowDialog(this IDialogService dialogService, string name, Action<IDialogResult>? callback) => dialogService.ShowDialog(name, new DialogParameters(), callback);

    /// <summary>
    /// Shows a modal dialog and completes when it closes. Use this wherever WPF code relied on
    /// <c>ShowDialog</c> blocking until the dialog closed.
    /// </summary>
    /// <remarks>Await the returned task. Waiting for it synchronously on the UI thread prevents that
    /// thread from processing the actions that close a non-blocking dialog.</remarks>
    public static Task<IDialogResult> ShowDialogAsync(this IDialogService dialogService, string name, IDialogParameters? parameters = null, string? windowName = null)
    {
        var completion = new TaskCompletionSource<IDialogResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            parameters ??= new DialogParameters();
            if (dialogService is DialogService service) service.ShowDialogWithoutWaiting(name, parameters, result => completion.TrySetResult(result), windowName);
            else dialogService.ShowDialog(name, parameters, result => completion.TrySetResult(result), windowName);
        }
        catch (Exception error)
        {
            completion.TrySetException(error);
        }
        return completion.Task;
    }

    /// <summary>Shows a non-modal dialog and completes when it closes.</summary>
    public static Task<IDialogResult> ShowAsync(this IDialogService dialogService, string name, IDialogParameters? parameters = null, string? windowName = null)
    {
        var completion = new TaskCompletionSource<IDialogResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            dialogService.Show(name, parameters ?? new DialogParameters(), result => completion.TrySetResult(result), windowName);
        }
        catch (Exception error)
        {
            completion.TrySetException(error);
        }
        return completion.Task;
    }
}
