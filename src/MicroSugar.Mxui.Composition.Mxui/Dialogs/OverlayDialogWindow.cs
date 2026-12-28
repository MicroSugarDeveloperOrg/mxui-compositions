using System.ComponentModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.Composition.Services.Dialogs;

/// <summary>
/// Overlay popup used by <see cref="OverlayDialogWindow"/>: Esc goes through the dialog's close request
/// (so <see cref="IDialogAware.CanCloseDialog"/> is asked) instead of closing the popup directly, and a
/// close started elsewhere (the theme's close button) can be cancelled with <see cref="CancelClose"/>, and a
/// popup the scene closed without asking (mxui closes every overlay popup when the window loses focus) can be
/// put back with <see cref="Restore"/>.
/// </summary>
public class DialogOverlayPopup : DrawingOverlayPopup
{
    private IDisposable? _cancelDeferral;
    private bool _restoring;

    /// <summary>Use the theme's <see cref="DrawingOverlayPopup"/> template (styles match the style key, not the subclass).</summary>
    public override Type StyleKey => typeof(DrawingOverlayPopup);

    internal Action? EscapeRequested { get; set; }

    /// <summary>
    /// Call from a <see cref="DrawingPopup.Closing"/> handler to keep the popup open. The popup stays
    /// mounted through a closing deferral and is re-opened once the <c>IsOpen = false</c> change completes
    /// (re-opening while closing cancels the close in <see cref="DrawingPopup"/>).
    /// </summary>
    public void CancelClose(DrawingPopupClosingEventArgs args)
    {
        if (args is null) throw new ArgumentNullException(nameof(args));
        _cancelDeferral ??= args.GetDeferral();
    }

    /// <summary>A restored popup does not take focus: its window is inactive, and taking focus would lose it again.</summary>
    public override bool TakesFocusOnOpen => !_restoring && base.TakesFocusOnOpen;

    /// <summary>
    /// Re-opens a popup the scene closed without asking, without taking focus. False while that close is still
    /// unwinding (the popup cannot open yet) or when <paramref name="target"/> cannot host it: try again later.
    /// </summary>
    public bool Restore(IDrawingElement target)
    {
        if (IsOpen) return true;
        _restoring = true;
        _skipInitialFocus = true; // FocusInitial runs after opening; native focus in an inactive window loses it again
        try
        {
            if (Show(target) || IsOpen) return true;
            _skipInitialFocus = false;
            return false;
        }
        finally { _restoring = false; }
    }

    private bool _skipInitialFocus;

    protected override void FocusInitial()
    {
        if (_skipInitialFocus)
        {
            _skipInitialFocus = false;
            return;
        }
        base.FocusInitial();
    }

    protected override void OnBindablePropertySetCompleted(MicroSugar.Mxui.Data.BindableProperty property)
    {
        base.OnBindablePropertySetCompleted(property);
        if (property != IsOpenProperty || _cancelDeferral is not { } deferral || IsOpen) return;
        _cancelDeferral = null;
        IsOpen = true;
        deferral.Dispose();
    }

    public override bool DismissFromKey(KeyEventArgs args)
    {
        if (!args.Handled && !args.IsComposing && args.Key == Key.Escape && EscapeRequested is { } request)
        {
            args.Handled = true;
            request();
            return true;
        }
        return base.DismissFromKey(args);
    }
}

/// <summary>
/// <see cref="IDialogWindow"/> shown as an in-scene layer (<see cref="DrawingOverlayPopup"/>) over the
/// owner window — every platform, no second native window. Modal dialogs dim and block the window
/// beneath; <c>Show</c> (non-modal) leaves it usable.
/// <para>
/// <c>ShowDialog</c> does not block: it returns at once and the dialog service calls back on close.
/// The theme's title-bar close button is hidden by default (<see cref="ShowCloseButton"/>); Esc and
/// the close button both ask <see cref="IDialogAware.CanCloseDialog"/>. Like a WPF dialog it stays open when
/// the window loses focus (mxui closes overlay popups then; the dialog puts itself back).
/// </para>
/// Customise by deriving and overriding <see cref="CreatePopup"/>, then register with
/// <c>RegisterDialogWindow&lt;T&gt;(name)</c>.
/// </summary>
public class OverlayDialogWindow : IDialogWindow, IBlockingDialogWindow
{
    private readonly MxuiDialogHost _host;
    private DialogOverlayPopup? _popup;
    private IDrawingElement? _target;
    private object? _content;
    private object? _dataContext;
    private string? _title;
    private bool _closeApproved;
    private bool _closed;
    private bool _shown;
    private bool _restorePending;

    public OverlayDialogWindow(MxuiDialogHost host) => _host = host ?? throw new ArgumentNullException(nameof(host));

    public event EventHandler<CancelEventArgs>? Closing;
    public event EventHandler? Closed;

    /// <summary>The popup that hosts the dialog (created on first access).</summary>
    public DialogOverlayPopup Popup => _popup ??= InitializePopup();

    /// <summary>Show the theme's close button (default false). Its close is cancelled when
    /// <see cref="IDialogAware.CanCloseDialog"/> returns false.</summary>
    public bool ShowCloseButton { get; set; }

    /// <summary>Theme chrome around the content, used to size the overlay to its content.</summary>
    public double ChromeWidth { get; set; } = 48;
    public double ChromeHeight { get; set; } = 112;

    public bool IsOpen => _popup is { IsOpen: true };

    public object? Content
    {
        get => _content;
        set
        {
            _content = value;
            if (_popup is { IsDisposed: false }) _popup.Content = value;
        }
    }

    public object? DataContext
    {
        get => _dataContext;
        set
        {
            _dataContext = value;
            if (_popup is not null) _popup.DataContext = value;
        }
    }

    public string? Title
    {
        get => _title;
        set
        {
            _title = value;
            if (_popup is not null) _popup.Title = value;
        }
    }

    public IDialogResult? Result { get; set; }

    public void Show() => Present(false);

    public void ShowDialog() => Present(true);

    public bool SupportsBlockingDialog => _host.Options.CanRunBlockingDialog(usesOverlay: true);

    public void ShowDialogBlocking() => _host.Options.RunBlockingDialog(this, usesOverlay: true);

    public void Close()
    {
        if (_closed) return;
        if (_restorePending)
        {
            // Dropped by the scene and about to be put back: closing now just cancels that.
            if (!RaiseClosing()) return;
            _closeApproved = true;
            FinishClose();
            return;
        }
        if (!IsOpen || !RaiseClosing()) return;
        _closeApproved = true;
        Popup.Close();
    }

    /// <summary>Creates the popup; override to change the chrome (width, mask, title template…).</summary>
    protected virtual DialogOverlayPopup CreatePopup() => new()
    {
        IsModal = true,
        IsLightDismissEnabled = false,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private DialogOverlayPopup InitializePopup()
    {
        var popup = CreatePopup();
        popup.EscapeRequested = Close;
        popup.Closing += OnPopupClosing;
        popup.Closed += OnPopupClosed;
        popup.Title = _title;
        popup.DataContext = _dataContext;
        popup.Content = _content;
        return popup;
    }

    private void Present(bool modal)
    {
        if (_shown) throw new InvalidOperationException("A dialog window can be shown only once.");
        var popup = Popup;
        popup.IsModal = modal;
        popup.IsCloseButtonVisible = ShowCloseButton;
        _target = _host.GetOverlayTarget()
            ?? throw new DialogException("There is no window to show the dialog on: the owner window's content is not a DrawingScene, or the application has not started.");
        SizeToContent(popup, _target);
        if (!popup.Show(_target) && !popup.IsOpen && !_restorePending) // dropped while showing (inactive window): put back later
            throw new DialogException("The overlay dialog could not be shown: the owner element is hidden, disabled or not in a scene.");
        _shown = true;
    }

    private void SizeToContent(DialogOverlayPopup popup, IDrawingElement target)
    {
        if (_content is not DrawingElement content) return;
        var autoWidth = !MxuiDialogHost.IsExplicitSize(popup.Width) && !MxuiDialogHost.IsExplicitSize(content.Width);
        if (!MxuiDialogHost.IsExplicitSize(popup.Width))
            popup.Width = autoWidth ? AutoWidth() : content.Width + ChromeWidth;
        var autoHeight = !MxuiDialogHost.IsExplicitSize(popup.Height);

        // Natural width of the content, measured without a width limit (so refits do not oscillate), and never
        // narrower than DefaultDialogWidth: dialogs whose content is narrower keep their width. The viewport
        // caps only the part that comes from the content.
        double AutoWidth()
        {
            content.Measure(double.PositiveInfinity, double.PositiveInfinity);
            var natural = Math.Ceiling(content.DesiredSize.Width) + ChromeWidth;
            var viewport = target.LayoutRect.Width;
            if (viewport > 0) natural = Math.Min(natural, viewport - 80);
            return Math.Max(_host.Options.DefaultDialogWidth, natural);
        }

        double FitWithinWindow(double height)
        {
            var windowHeight = target.LayoutRect.Height;
            var limit = windowHeight > 0 ? Math.Max(240, windowHeight - 80) : double.PositiveInfinity;
            return Math.Min(height, limit);
        }

        if (autoHeight && MxuiDialogHost.IsExplicitSize(content.Height))
        {
            popup.Height = FitWithinWindow(content.Height + ChromeHeight);
            autoHeight = false;
        }
        if (!autoWidth && !autoHeight) return;

        // The template puts the body in a scroll area. Refit after the first layout
        // so that the measured body also reflects its applied theme.
        void Fit()
        {
            if (autoWidth)
            {
                var width = AutoWidth();
                if (Math.Abs(popup.Width - width) > 1) popup.Width = width;
            }
            // Also leaves the content measured at the popup's width after the unbounded width measure.
            content.Measure(Math.Max(0, popup.Width - ChromeWidth), double.PositiveInfinity);
            if (!autoHeight) return;
            var height = FitWithinWindow(Math.Ceiling(content.DesiredSize.Height) + ChromeHeight);
            if (double.IsNaN(popup.Height) || Math.Abs(popup.Height - height) > 1)
                popup.Height = height;
        }
        Fit();
        content.LayoutUpdated += (_, _) => { if (!_closed) Fit(); };
    }

    private bool RaiseClosing()
    {
        var args = new CancelEventArgs();
        Closing?.Invoke(this, args);
        return !args.Cancel;
    }

    private void OnPopupClosing(object? sender, DrawingPopupClosingEventArgs e)
    {
        if (_closeApproved || _closed) return;
        // Closed by the theme (close button) rather than by Close(): ask the dialog now.
        if (RaiseClosing()) _closeApproved = true;
        else _popup!.CancelClose(e);
    }

    private void OnPopupClosed(object? sender, EventArgs e)
    {
        if (_closed) return;
        // Closed without going through Closing: the scene dropped its popups (window deactivated). A dialog
        // only closes when asked, so put it back unless its window is gone.
        if (!_closeApproved && TryGetLiveScene(out _, out var scene))
        {
            RestoreLater(scene);
            return;
        }
        FinishClose();
    }

    private bool TryGetLiveScene(out DrawingElement target, out DrawingScene scene)
    {
        target = (_target as DrawingElement)!;
        scene = (target is null ? null : DrawingTree.GetVisualRoot(target) as DrawingScene)!;
        return target is { IsDisposed: false } && scene is { IsDisposed: false };
    }

    /// <summary>
    /// Puts the popup back after the close that dropped it, from a queued dispatcher callback (re-opening
    /// inside that close leaves the popup half-closed). If it still cannot open, it is retried with a growing
    /// delay for as long as the window is alive; the dialog stays open meanwhile and
    /// <see cref="Close"/> still works. Without an application (tests) it retries after each layout pass.
    /// </summary>
    private void RestoreLater(DrawingScene scene)
    {
        _restorePending = true;
        var dispatcher = MxuiDialogHost.Application?.Dispatcher;
        var delay = 0;

        void Attempt()
        {
            if (!_restorePending || _closed) return;
            if (!TryGetLiveScene(out var target, out _))
            {
                _restorePending = false;
                FinishClose(); // the window has gone: the dialog goes with it
                return;
            }
            if (_popup!.Restore(target))
            {
                _restorePending = false;
                return;
            }
            Schedule();
        }

        void Schedule()
        {
            if (dispatcher is not null)
            {
                if (delay == 0) dispatcher.Post(Attempt);
                else _ = Task.Delay(delay).ContinueWith(_ => dispatcher.InvokeAsync(Attempt), TaskScheduler.Default);
                delay = delay == 0 ? 50 : Math.Min(delay * 2, 1000);
                return;
            }
            void OnLayoutUpdated(object? sender, EventArgs e)
            {
                scene.LayoutUpdated -= OnLayoutUpdated;
                Attempt();
            }
            scene.LayoutUpdated += OnLayoutUpdated;
        }

        Schedule();
    }

    private void FinishClose()
    {
        if (_closed) return;
        _closed = true;
        Closed?.Invoke(this, EventArgs.Empty);
        // The popup is unmounted; release the view (it belongs to the dialog service's caller).
        if (_popup is { IsDisposed: false }) _popup.Content = null;
    }
}
