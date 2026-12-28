using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.Composition.Services.Dialogs;

/// <summary>Built-in dialog window names for <c>ShowDialog(name, parameters, callback, windowName)</c>.</summary>
public static class DialogWindowNames
{
    /// <summary>In-scene modal layer (<see cref="OverlayDialogWindow"/>); works on every platform.</summary>
    public const string Overlay = "Overlay";

    /// <summary>Separate native window (<see cref="NativeDialogWindow"/>); falls back to the overlay
    /// on single-window platforms (mobile, Wasm).</summary>
    public const string Native = "Native";
}

/// <summary>How dialogs are presented. Registered as a singleton; change it in <c>ConfigureDialogs</c>.</summary>
public sealed class MxuiDialogOptions
{
    /// <summary>The window used when neither the caller nor the dialog registration names one.</summary>
    public string DefaultWindowName { get; set; } = DialogWindowNames.Overlay;

    /// <summary>
    /// Shows native dialog windows. The default works on every platform that can block its windows; replace it only
    /// for a presentation of your own.
    /// </summary>
    public INativeDialogPresenter NativeDialogPresenter
    {
        get => _nativeDialogPresenter;
        set => _nativeDialogPresenter = value ?? throw new ArgumentNullException(nameof(value));
    }

    private INativeDialogPresenter _nativeDialogPresenter = new NativeDialogPresenter();

    /// <summary>Replaces the message loop of explicit <c>ShowDialogBlocking</c> calls. Without one the application's
    /// dispatcher processes messages, wherever the platform can do that inside an event.</summary>
    public Action<IDialogWindow>? BlockingDialogRunner { get; set; }

    /// <summary>Optional check whether a nested loop can run in the current UI execution context.</summary>
    public Func<bool>? BlockingDialogAvailability { get; set; }

    /// <summary>Whether <c>ShowDialogBlocking</c> may wait for an overlay in the owner's drawing scene.
    /// A native request that falls back to an overlay uses the same policy.</summary>
    public bool AllowBlockingOverlay { get; set; } = true;

    internal bool CanUseBlockingDialog =>
        MxuiDialogHost.Application?.Dispatcher.IsInvokeRequired != true &&
        (BlockingDialogAvailability?.Invoke() ?? true) &&
        (BlockingDialogRunner is not null || DialogModalLoop.IsSupported);

    internal bool CanRunBlockingDialog(bool usesOverlay) => (!usesOverlay || AllowBlockingOverlay) && CanUseBlockingDialog;

    internal void RunBlockingDialog(IDialogWindow window, bool usesOverlay)
    {
        if (!CanRunBlockingDialog(usesOverlay))
            throw new NotSupportedException("This platform does not support blocking dialogs. Use ShowDialogAsync instead.");

        if (BlockingDialogRunner is { } runner) runner(window);
        else if (!DialogModalLoop.Run(window, window.ShowDialog))
            throw new DialogException("The application ended before the dialog closed.");
    }

    /// <summary>Use the overlay when the platform cannot open a second native window (default true).</summary>
    public bool UseOverlayWhenSingleWindow { get; set; } = true;

    /// <summary>Overrides the window that owns new dialogs (default: topmost open native dialog, else the main window).</summary>
    public Func<IWindow?>? OwnerWindow { get; set; }

    /// <summary>Overrides the element overlays are placed on (default: the owner window's scene content).</summary>
    public Func<IDrawingElement?>? OverlayTarget { get; set; }

    /// <summary>Overrides multi-window detection (default: <see cref="IWindowManager.IsMultiWindowSupported"/>).</summary>
    public Func<bool>? IsMultiWindowSupported { get; set; }

    /// <summary>Dialog width (overlay and native window) when the dialog view has no explicit width.</summary>
    public double DefaultDialogWidth { get; set; } = 520;
}

/// <summary>
/// Tracks open native dialogs so nested dialogs get the right owner: a dialog opened from a native dialog
/// window is owned by (or overlays) that window rather than the main window.
/// </summary>
public sealed class MxuiDialogHost
{
    private readonly List<IWindow> _openNativeWindows = new();

    public MxuiDialogHost(MxuiDialogOptions options) => Options = options ?? throw new ArgumentNullException(nameof(options));

    public MxuiDialogOptions Options { get; }

    public static IMxuiApplication? Application => MxuiApplication.IsInitialized ? MxuiApplication.SharedApplication : null;

    public bool IsMultiWindowSupported =>
        Options.IsMultiWindowSupported?.Invoke() ?? Application?.Windows.IsMultiWindowSupported ?? false;

    public IWindow? GetOwnerWindow()
    {
        if (Options.OwnerWindow?.Invoke() is { } owner) return owner;
        lock (_openNativeWindows)
            if (_openNativeWindows.Count > 0) return _openNativeWindows[^1];
        return (Application as IApplicationMainViewHost)?.MainWindow ?? Application?.MainView as IWindow;
    }

    public IDrawingElement? GetOverlayTarget() =>
        Options.OverlayTarget?.Invoke() ?? GetSceneContent(GetOwnerWindow());

    /// <summary>True for a finite positive Width or Height. Unset values may be NaN or zero.</summary>
    public static bool IsExplicitSize(double value) => value > 0 && double.IsFinite(value);

    /// <summary>The root element of a window whose content is a <see cref="DrawingContentView"/> hosting a <see cref="DrawingScene"/>.</summary>
    public static IDrawingElement? GetSceneContent(IWindow? window) =>
        window?.Content is DrawingContentView { Content: DrawingScene scene } ? scene.Content : null;

    internal void Opened(IWindow window)
    {
        lock (_openNativeWindows) _openNativeWindows.Add(window);
    }

    internal void Closed(IWindow window)
    {
        lock (_openNativeWindows) _openNativeWindows.Remove(window);
    }
}
