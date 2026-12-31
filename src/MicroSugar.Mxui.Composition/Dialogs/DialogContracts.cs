using System.ComponentModel;
using MicroSugar.Mxui.Composition.Common;

namespace MicroSugar.Mxui.Composition.Services.Dialogs;

/// <summary>Dialog outcome (Prism 8: <c>Prism.Services.Dialogs.ButtonResult</c>; same values).</summary>
public enum ButtonResult
{
    Abort = 3,
    Cancel = 2,
    Ignore = 5,
    No = 7,
    None = 0,
    OK = 1,
    Retry = 4,
    Yes = 6,
}

/// <summary>Parameters passed into and out of a dialog (Prism 8: <c>IDialogParameters</c>).</summary>
public interface IDialogParameters : IParameters { }

/// <summary>Prism 8: <c>Prism.Services.Dialogs.DialogParameters</c>.</summary>
public class DialogParameters : ParametersBase, IDialogParameters
{
    public DialogParameters() { }
    public DialogParameters(string? query) : base(query) { }
}

/// <summary>Prism 8: <c>Prism.Services.Dialogs.IDialogResult</c>.</summary>
public interface IDialogResult
{
    IDialogParameters Parameters { get; }
    ButtonResult Result { get; }
}

/// <summary>Prism 8: <c>Prism.Services.Dialogs.DialogResult</c>.</summary>
public class DialogResult : IDialogResult
{
    public DialogResult() { }
    public DialogResult(ButtonResult result) => Result = result;
    public DialogResult(ButtonResult result, IDialogParameters parameters)
    {
        Result = result;
        Parameters = parameters ?? new DialogParameters();
    }

    public IDialogParameters Parameters { get; private set; } = new DialogParameters();
    public ButtonResult Result { get; private set; } = ButtonResult.None;
}

/// <summary>
/// Implemented by a dialog's view model (or view). Identical to Prism 8 <c>IDialogAware</c>.
/// </summary>
public interface IDialogAware
{
    /// <summary>Asked before the dialog closes (by <see cref="RequestClose"/>, Esc or the window's close button).</summary>
    bool CanCloseDialog();
    void OnDialogClosed();
    void OnDialogOpened(IDialogParameters parameters);
    string Title { get; }
    event Action<IDialogResult> RequestClose;
}

/// <summary>Optional asynchronous close confirmation for a dialog view or view model.</summary>
/// <remarks>
/// The service starts confirmation on the dialog's UI context. A declined or failed confirmation keeps the
/// dialog open. If another result is requested while confirmation is pending, approval closes with
/// the latest result. A decline or failure starts a new confirmation for that result.
/// </remarks>
public interface IDialogAwareAsync : IDialogAware
{
    /// <summary>Determines whether the current request to close the dialog may proceed.</summary>
    ValueTask<bool> CanCloseDialogAsync();
}

/// <summary>
/// Shows registered dialogs (Prism 8: <c>Prism.Services.Dialogs.IDialogService</c>).
/// <para>
/// <c>ShowDialog</c> returns when the dialog closes only on hosts that have a blocking modal loop
/// (a native window on a desktop platform). Scene overlays and other platforms return
/// immediately and call <c>callback</c> on close; code that must work everywhere should await
/// <see cref="IDialogServiceExtensions.ShowDialogAsync(IDialogService, string, IDialogParameters?, string?)"/>.
/// </para>
/// </summary>
public interface IDialogService
{
    void Show(string name, IDialogParameters? parameters, Action<IDialogResult>? callback);
    void Show(string name, IDialogParameters? parameters, Action<IDialogResult>? callback, string? windowName);
    void ShowDialog(string name, IDialogParameters? parameters, Action<IDialogResult>? callback);
    void ShowDialog(string name, IDialogParameters? parameters, Action<IDialogResult>? callback, string? windowName);

    /// <summary>Shows a modal dialog synchronously on hosts supporting a nested UI loop.</summary>
    /// <exception cref="NotSupportedException">This service or host cannot run a blocking dialog. Use
    /// <see cref="IDialogServiceExtensions.ShowDialogAsync(IDialogService, string, IDialogParameters?, string?)"/> instead.</exception>
    void ShowDialogBlocking(string name, IDialogParameters? parameters = null, Action<IDialogResult>? callback = null, string? windowName = null)
        => throw new NotSupportedException("This dialog service does not support blocking dialogs. Use ShowDialogAsync instead.");
}

/// <summary>
/// Host of a dialog's content (Prism 8: <c>IDialogWindow</c>, without the WPF types).
/// UI adapters implement it as an in-scene overlay or as a native window; register custom hosts with
/// <c>RegisterDialogWindow&lt;T&gt;(name)</c>.
/// </summary>
public interface IDialogWindow
{
    /// <summary>The dialog view.</summary>
    object? Content { get; set; }
    /// <summary>The dialog view model (the <see cref="IDialogAware"/>).</summary>
    object? DataContext { get; set; }
    string? Title { get; set; }
    IDialogResult? Result { get; set; }

    /// <summary>Raised before closing; set <see cref="CancelEventArgs.Cancel"/> to keep the dialog open.</summary>
    event EventHandler<CancelEventArgs>? Closing;
    /// <summary>Raised once the dialog is gone.</summary>
    event EventHandler? Closed;

    /// <summary>Shows without blocking other input.</summary>
    void Show();
    /// <summary>Shows modally. May block (native modal loop) or return immediately (overlay).</summary>
    void ShowDialog();
    /// <summary>Requests close; <see cref="Closing"/> may cancel it.</summary>
    void Close();
}

/// <summary>A window whose <see cref="IDialogWindow.ShowDialog"/> may wait can also be shown modally without waiting.</summary>
internal interface INonBlockingDialogWindow
{
    void ShowDialogWithoutWaiting();
}

/// <summary>An optional dialog window capability for explicitly blocking modal calls.</summary>
public interface IBlockingDialogWindow
{
    /// <summary>Whether the current host can show this window synchronously.</summary>
    bool SupportsBlockingDialog { get; }

    /// <summary>Presents modally and returns only after the dialog has closed.</summary>
    void ShowDialogBlocking();
}

/// <summary>Thrown when a dialog cannot be shown.</summary>
public sealed class DialogException : Exception
{
    public DialogException(string message) : base(message) { }
    public DialogException(string message, Exception inner) : base(message, inner) { }
}
