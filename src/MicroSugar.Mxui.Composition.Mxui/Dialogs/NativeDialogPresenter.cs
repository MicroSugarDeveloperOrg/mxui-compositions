using System.Runtime.CompilerServices;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Composition.Services.Dialogs;

/// <summary>
/// Platform part of <see cref="NativeDialogWindow"/>: shows the dialog's native window, ties it to its owner
/// and keeps the owner from taking input while a modal dialog is open.
/// <para>
/// <see cref="NativeDialogPresenter"/> does this on every platform with more than one window. Single-window platforms
/// (iOS, Android, Wasm) need none: native dialogs fall back to the overlay there.
/// </para>
/// </summary>
public interface INativeDialogPresenter
{
    /// <summary>
    /// True when <c>IDialogService.ShowDialog</c> returns only after the dialog has closed, as in WPF and Prism.
    /// <see cref="Show"/> itself need not wait. When false, <c>ShowDialog</c> returns once the dialog is open.
    /// <c>ShowDialogAsync</c> never blocks its caller.
    /// </summary>
    bool BlocksUntilClosed { get; }

    /// <summary>
    /// Shows <paramref name="dialog"/> (already given its content, size and <see cref="IWindow.Owner"/>).
    /// For a modal dialog the owner must not take input until <see cref="OnClosed"/>.
    /// </summary>
    void Show(IWindow dialog, IWindow? owner, bool modal);

    /// <summary>
    /// Called once the dialog window has closed, before the dialog's result callback runs, so that a dialog
    /// opened from the callback finds its owner usable again.
    /// </summary>
    void OnClosed(IWindow dialog, IWindow? owner, bool modal);
}

/// <summary>
/// Shows a modal dialog with <see cref="Window.ShowDialogAsync(IWindow?, WindowModality)"/>: the other windows of the
/// application take no input until it closes, and <c>ShowDialog</c> waits wherever the platform can process messages
/// inside an event. A platform without modal windows only stops the owner's mxui content from taking pointer input.
/// </summary>
public class NativeDialogPresenter : INativeDialogPresenter
{
    private readonly ConditionalWeakTable<IWindow, DrawingElement> _blockedContent = new();

    public virtual bool BlocksUntilClosed => DialogModalLoop.IsSupported;

    public virtual void Show(IWindow dialog, IWindow? owner, bool modal)
    {
        if (dialog is null) throw new ArgumentNullException(nameof(dialog));
        if (!modal) { dialog.Show(); return; }
        if (dialog is Window window && TryShowAsDialog(window, owner)) return;
        BlockOwnerContent(dialog, owner);
        dialog.Show();
    }

    private static bool TryShowAsDialog(Window dialog, IWindow? owner)
    {
        try { _ = dialog.ShowDialogAsync(owner); return true; }
        catch (NotSupportedException) { return false; }
    }

    public virtual void OnClosed(IWindow dialog, IWindow? owner, bool modal)
    {
        if (dialog is null) throw new ArgumentNullException(nameof(dialog));
        RestoreOwnerContent(dialog);
    }

    /// <summary>Stops the owner's mxui content from taking pointer input while <paramref name="dialog"/> is open.</summary>
    protected void BlockOwnerContent(IWindow dialog, IWindow? owner)
    {
        if (MxuiDialogHost.GetSceneContent(owner) is DrawingElement content && content.IsHitTestVisible)
        {
            content.IsHitTestVisible = false;
            _blockedContent.AddOrUpdate(dialog, content);
        }
    }

    /// <summary>
    /// The native window behind an mxui window (<c>Form</c>, <c>Microsoft.UI.Xaml.Window</c>, <c>Gtk.Window</c>,
    /// <c>NSWindow</c>…), or null while the window has no platform handler yet.
    /// </summary>
    protected static T? GetPlatformWindow<T>(IWindow? window) where T : class =>
        window?.Handler?.PlatformView is PlatformView<T> { IsDisposed: false } platformView ? platformView.View : null;

    /// <summary>Undoes <see cref="BlockOwnerContent"/> for <paramref name="dialog"/>.</summary>
    protected void RestoreOwnerContent(IWindow dialog)
    {
        if (!_blockedContent.TryGetValue(dialog, out var content)) return;
        _blockedContent.Remove(dialog);
        if (!content.IsDisposed) content.IsHitTestVisible = true;
    }
}
