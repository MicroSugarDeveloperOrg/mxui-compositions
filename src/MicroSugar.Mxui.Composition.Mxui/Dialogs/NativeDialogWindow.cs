using System.ComponentModel;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.Composition.Services.Dialogs;

/// <summary>
/// <see cref="IDialogWindow"/> shown as a separate native mxui <see cref="Window"/> owned by the current
/// window (the closest equivalent of Prism's WPF <c>DialogWindow</c>).
/// <list type="bullet">
/// <item>Shown through <see cref="MxuiDialogOptions.NativeDialogPresenter"/>, which ties the window to its owner
/// natively and blocks the application's other windows while a modal dialog is open. Where the platform can process
/// messages inside an event (<see cref="INativeDialogPresenter.BlocksUntilClosed"/>), <c>ShowDialog</c> returns after
/// the dialog has closed, exactly like WPF; elsewhere it returns once the dialog is open (use <c>ShowDialogAsync</c> to wait).</item>
/// <item>Single-window platforms (mobile, Wasm): falls back to <see cref="OverlayDialogWindow"/>
/// unless <see cref="MxuiDialogOptions.UseOverlayWhenSingleWindow"/> is false.</item>
/// </list>
/// The close button and an unhandled Esc in a modal window ask <see cref="IDialogAware.CanCloseDialog"/>.
/// Customise by deriving and overriding <see cref="CreateWindow"/>, then register with
/// <c>RegisterDialogWindow&lt;T&gt;(name)</c>.
/// </summary>
public class NativeDialogWindow : IDialogWindow, IBlockingDialogWindow, INonBlockingDialogWindow
{
    private readonly MxuiDialogHost _host;
    private Window? _window;
    private DrawingScene? _scene;
    private OverlayDialogWindow? _fallback;
    private INativeDialogPresenter? _presenter;
    private bool _modal;
    private IWindow? _owner;
    private object? _content;
    private object? _dataContext;
    private string? _title;
    private bool _shown;
    private bool _closed;
    private bool _returnsToOwner;

    public NativeDialogWindow(MxuiDialogHost host) => _host = host ?? throw new ArgumentNullException(nameof(host));

    public event EventHandler<CancelEventArgs>? Closing;
    public event EventHandler? Closed;

    /// <summary>The native window (null until shown, and when the overlay fallback is used).</summary>
    public Window? Window => _window;

    /// <summary>True when this dialog is presented through the overlay fallback.</summary>
    public bool IsOverlayFallback => _fallback is not null;

    public object? Content
    {
        get => _content;
        set
        {
            _content = value;
            if (_fallback is not null) _fallback.Content = value;
            else if (_scene is { IsDisposed: false } && (value is null || value is IDrawingElement)) _scene.Content = value as IDrawingElement;
        }
    }

    public object? DataContext
    {
        get => _dataContext;
        set
        {
            _dataContext = value;
            if (_fallback is not null) _fallback.DataContext = value;
        }
    }

    public string? Title
    {
        get => _title;
        set
        {
            _title = value;
            if (_fallback is not null) _fallback.Title = value;
            if (_window is not null) _window.Title = value;
        }
    }

    public IDialogResult? Result { get; set; }

    public void Show() => Present(false);

    /// <summary>Shows modally. Waits for the dialog to close when the presenter says so
    /// (<see cref="INativeDialogPresenter.BlocksUntilClosed"/>).</summary>
    public void ShowDialog()
    {
        if (UsesBlockingNativePresenter && DialogModalLoop.IsSupported) DialogModalLoop.Run(this, () => Present(true));
        else Present(true);
    }

    void INonBlockingDialogWindow.ShowDialogWithoutWaiting() => Present(true);

    public bool SupportsBlockingDialog => UsesBlockingNativePresenter
        ? _host.Options.CanUseBlockingDialog
        : _host.Options.CanRunBlockingDialog(usesOverlay: UsesOverlayFallback);

    private bool UsesBlockingNativePresenter =>
        _host.IsMultiWindowSupported && _host.Options.NativeDialogPresenter.BlocksUntilClosed;

    private bool UsesOverlayFallback =>
        !_host.IsMultiWindowSupported && _host.Options.UseOverlayWhenSingleWindow;

    public void ShowDialogBlocking()
    {
        if (UsesBlockingNativePresenter && _host.Options.CanUseBlockingDialog)
        {
            ShowDialog();
            return;
        }
        _host.Options.RunBlockingDialog(this, usesOverlay: UsesOverlayFallback);
    }

    public void Close()
    {
        if (_fallback is not null) { _fallback.Close(); return; }
        if (_window is not null && !_closed) _window.Close();
    }

    /// <summary>Space between the window edge and the dialog view.</summary>
    public Thickness ContentPadding { get; set; } = new(24);

    /// <summary>Theme resource used as the window background.</summary>
    public string BackgroundResourceKey { get; set; } = "antd.surface";

    /// <summary>
    /// Sizes the window so its client area fits the dialog, respecting the view's minimum and maximum
    /// dimensions. Auto width follows the content's natural width (measured without a width limit), is never
    /// narrower than <see cref="MxuiDialogOptions.DefaultDialogWidth"/>, and keeps the window 80 DIP inside the
    /// screen's work area; auto height follows the content measured at that width. Both are refitted while open. <c>ClientWidth/ClientHeight</c> are reported by the platform,
    /// so the outer <c>Width/Height</c> are set: the frame is estimated until the platform reports the
    /// client area, then measured as outer minus client.
    /// </summary>
    protected virtual void SizeToContent(Window window, DrawingElement root, DrawingElement? view)
    {
        var horizontal = ContentPadding.Horizontal + (view?.Margin.Horizontal ?? 0);
        var vertical = ContentPadding.Vertical + (view?.Margin.Vertical ?? 0);

        double ClientWidth(double frameWidth)
        {
            if (view is null) return _host.Options.DefaultDialogWidth;
            var requested = MxuiDialogHost.IsExplicitSize(view.Width) ? view.Width : AutoWidth(frameWidth);
            return Limit(requested, view.MinWidth, view.MaxWidth) + horizontal;
        }

        // Natural width of the view, measured without a width limit, so it does not depend on the window's
        // current width and refits do not oscillate. DefaultDialogWidth stays the lower bound: dialogs whose
        // content is narrower keep their width. The work area caps only the part that comes from the content.
        double AutoWidth(double frameWidth)
        {
            var minimum = _host.Options.DefaultDialogWidth - horizontal;
            root.Measure(double.PositiveInfinity, double.PositiveInfinity);
            var natural = Math.Ceiling(root.DesiredSize.Width) - horizontal;
            var workArea = GetWorkAreaWidth(window);
            if (workArea is > 0) natural = Math.Min(natural, workArea.Value - ScreenMargin - frameWidth - horizontal);
            return Math.Max(minimum, natural);
        }

        double ClientHeight(double width)
        {
            if (view is not null && MxuiDialogHost.IsExplicitSize(view.Height))
            {
                // Leave the content measured at the dialog's width after the unbounded width measure.
                if (!MxuiDialogHost.IsExplicitSize(view.Width)) root.Measure(width, double.PositiveInfinity);
                return Limit(view.Height, view.MinHeight, view.MaxHeight) + vertical;
            }

            root.Measure(width, double.PositiveInfinity);
            var desired = Math.Ceiling(Math.Max(MinimumHeight, root.DesiredSize.Height));
            return view is null ? desired : Limit(desired - vertical, view.MinHeight, view.MaxHeight) + vertical;
        }

        static double Limit(double request, double minimum, double maximum) =>
            Math.Max(MxuiDialogHost.IsExplicitSize(minimum) ? minimum : 0,
                MxuiDialogHost.IsExplicitSize(maximum) ? Math.Min(maximum, request) : request);

        void Apply()
        {
            var frameWidth = window.ClientWidth > 0 && window.Width > window.ClientWidth ? window.Width - window.ClientWidth : EstimatedFrameWidth;
            var frameHeight = window.ClientHeight > 0 && window.Height > window.ClientHeight ? window.Height - window.ClientHeight : EstimatedFrameHeight;
            var clientWidth = ClientWidth(frameWidth);
            var width = clientWidth + frameWidth;
            var height = ClientHeight(clientWidth) + frameHeight;
            if (double.IsNaN(window.Width) || Math.Abs(window.Width - width) > 1) window.Width = width;
            if (double.IsNaN(window.Height) || Math.Abs(window.Height - height) > 1) window.Height = height;
        }

        // Later fits run from the dispatcher, never inside the event: a window resize lays the content out
        // synchronously, so resizing from LayoutUpdated would resize again inside the platform's resize
        // (WinUI's AppWindow fails fast on that). Coalesced: one pending fit at a time.
        var dispatcher = MxuiDialogHost.Application?.Dispatcher;
        var fitPending = false;
        void ApplyLater()
        {
            if (_closed || fitPending) return;
            if (dispatcher is null) { Apply(); return; }
            fitPending = true;
            dispatcher.Post(() =>
            {
                fitPending = false;
                if (!_closed) Apply();
            });
        }

        Apply();
        window.Shown += (_, _) => ApplyLater();
        root.LayoutUpdated += (_, _) => ApplyLater();
    }

    /// <summary>
    /// Width of the work area (screen less taskbar or dock) of the screen the dialog opens on, or <c>null</c>
    /// when the platform does not report one. Auto width keeps the window 80 DIP inside it.
    /// </summary>
    protected virtual double? GetWorkAreaWidth(Window window)
    {
        var display = window.GetCurrentDisplay() ?? (_host.GetOwnerWindow() as Window)?.GetCurrentDisplay();
        if (display is null && MxuiDialogHost.Application?.Displays is { IsSupported: true } displays)
        {
            var all = displays.GetAllDisplays();
            display = all.FirstOrDefault(static item => item.IsPrimary) ?? all.FirstOrDefault();
        }
        return display?.EffectiveWorkArea.Width;
    }

    private const double ScreenMargin = 80;

    /// <summary>Window frame (borders + title bar) assumed before the platform reports the client area.</summary>
    public double EstimatedFrameWidth { get; set; } = 16;
    public double EstimatedFrameHeight { get; set; } = 39;

    /// <summary>Smallest client height when sizing to content.</summary>
    public double MinimumHeight { get; set; } = 120;

    /// <summary>Creates the native window; override to change its chrome (style, size, resize mode…).</summary>
    protected virtual Window CreateWindow() => new()
    {
        StartPosition = StartPosition.CenterParent,
        ShowInTaskbar = false,
        MinimizeBox = false,
        MaximizeBox = false,
    };

    private void Present(bool modal)
    {
        if (_shown) throw new InvalidOperationException("A dialog window can be shown only once.");
        _shown = true;

        if (UsesOverlayFallback)
        {
            PresentAsOverlay(modal);
            return;
        }

        if (_content is not IDrawingElement view)
            throw new DialogException("A native dialog's content must be a drawing element (the dialog view).");

        var window = _window = CreateWindow();
        window.Title = _title;
        var root = new DrawingBorder { Child = view, Padding = ContentPadding };
        _scene = new DrawingScene(MxuiDialogHost.Application) { Content = root };
        _scene.SetDynamicResource(DrawingElement.BackgroundProperty, BackgroundResourceKey);
        window.Content = new DrawingContentView(_scene);
        SizeToContent(window, root, view as DrawingElement);

        _owner = _host.GetOwnerWindow();
        if (_owner is not null && !ReferenceEquals(_owner, window)) window.Owner = _owner;
        window.Closing += OnWindowClosing;
        window.Closed += OnWindowClosed;
        _host.Opened(window);

        _modal = modal;
        if (modal) window.KeyDown += OnWindowKeyDown;
        _presenter = _host.Options.NativeDialogPresenter;
        _presenter.Show(window, _owner, modal); // a presenter with its own modal loop returns after close
        _returnsToOwner = window.IsDialog;
    }

    private void PresentAsOverlay(bool modal)
    {
        var overlay = _fallback = new OverlayDialogWindow(_host) { Content = _content, DataContext = _dataContext, Title = _title };
        overlay.Closing += (_, e) => Closing?.Invoke(this, e);
        overlay.Closed += (_, _) => { _closed = true; Closed?.Invoke(this, EventArgs.Empty); };
        if (modal) overlay.ShowDialog();
        else overlay.Show();
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs args)
    {
        if (_closed || args.Handled || args.IsComposing || args.Key != Key.Escape || args.Modifiers != ModifierKeys.None)
            return;

        if (_window?.TryInvokeInputBinding(args) == true) return;

        // The focused view, IME and popups have already had the key. A drawing editor may
        // still mark plain Esc as text-reserved, so handle it here as a dialog action.
        args.Handled = true;
        if (!args.IsRepeat) Close();
    }

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        var args = new CancelEventArgs();
        Closing?.Invoke(this, args);
        if (args.Cancel && e.IsCancelable) e.Cancel = true;
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        if (_closed) return;
        _closed = true;
        var window = _window!;
        window.KeyDown -= OnWindowKeyDown;
        window.Closing -= OnWindowClosing;
        window.Closed -= OnWindowClosed;
        _host.Closed(window);
        _presenter?.OnClosed(window, _owner, _modal);
        if (!_returnsToOwner) _owner?.Activate(); // a modal window has already returned to its owner
        Closed?.Invoke(this, EventArgs.Empty);
        if (_scene is { IsDisposed: false }) _scene.Content = null; // the view belongs to the caller
    }
}
