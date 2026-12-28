using MicroSugar.Mxui.Composition.Commands;
using MicroSugar.Mxui.Composition.Services.Dialogs;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.Composition.Mxui.Tests;

[TestClass]
public sealed class NativeDialogKeyboardTests
{
    [TestInitialize]
    public void Initialize()
    {
        var application = new KeyboardTestApplication();
        ApplicationBuilder.UseMxuiApp(() => application).Use(() => application).Build();
        application.ViewHandlerProvider!.AppendViewHandler<Window>(static () => new ClosingTestHost());
        application.ViewHandlerProvider.AppendViewHandler<DrawingContentView>(static () => new ClosingTestHost());
    }

    [TestMethod]
    public void ModalEscapeUsesCancelableCloseOncePerPress()
    {
        var dialog = CreateDialog(modal: true);
        var window = dialog.Window!;
        var closingCalls = 0;
        var closedCalls = 0;
        var allowClose = false;
        dialog.Closing += (_, args) =>
        {
            closingCalls++;
            args.Cancel = !allowClose;
        };
        dialog.Closed += (_, _) => closedCalls++;

        var escape = new KeyEventArgs(Key.Escape) { IsTextInputReserved = true };
        window.OnKeyDown(escape);
        Assert.IsTrue(escape.Handled);
        Assert.AreEqual(1, closingCalls);
        Assert.AreEqual(0, closedCalls);

        allowClose = true;
        window.OnKeyDown(new KeyEventArgs(Key.Escape, isRepeat: true));
        Assert.AreEqual(1, closingCalls, "Holding Esc must not retry a vetoed close.");
        Assert.AreEqual(0, closedCalls);

        window.OnKeyDown(new KeyEventArgs(Key.Escape));
        Assert.AreEqual(2, closingCalls);
        Assert.AreEqual(1, closedCalls);
        window.OnKeyDown(new KeyEventArgs(Key.Escape));
        Assert.AreEqual(1, closedCalls);
    }

    [TestMethod]
    public void ModalEscapeRespectsExistingKeyboardHandling()
    {
        var dialog = CreateDialog(modal: true);
        var window = dialog.Window!;
        var closingCalls = 0;
        dialog.Closing += (_, _) => closingCalls++;

        window.OnKeyDown(new KeyEventArgs(Key.Escape) { Handled = true });
        window.OnKeyDown(new KeyEventArgs(Key.Escape) { IsComposing = true });
        window.OnKeyDown(new KeyEventArgs(Key.Escape, ModifierKeys.Shift));

        var commandCalls = 0;
        window.InputBindings.Add(new KeyBinding
        {
            Gesture = new KeyGesture(Key.Escape),
            Command = new DelegateCommand(() => commandCalls++)
        });
        window.OnKeyDown(new KeyEventArgs(Key.Escape));
        Assert.AreEqual(1, commandCalls);
        Assert.AreEqual(0, closingCalls);

        dialog.Close();
        Assert.AreEqual(1, closingCalls);
    }

    [TestMethod]
    public void ModelessNativeDialogDoesNotClaimEscape()
    {
        var dialog = CreateDialog(modal: false);
        var closed = false;
        dialog.Closed += (_, _) => closed = true;

        var escape = new KeyEventArgs(Key.Escape);
        dialog.Window!.OnKeyDown(escape);
        Assert.IsFalse(escape.Handled);
        Assert.IsFalse(closed);

        dialog.Close();
        Assert.IsTrue(closed);
    }

    [TestMethod]
    [DataRow(true, 524d, 297d)]
    [DataRow(false, 804d, 267d)]
    public void NativeClientSizeRespectsContentLimitsAndPadding(bool useMaximum, double width, double height)
    {
        using var content = useMaximum
            ? new DrawingBorder { Width = 720, Height = 450, MaxWidth = 460, MaxHeight = 210 }
            : new DrawingBorder { MinWidth = 740, MinHeight = 180 };
        var dialog = CreateDialog(modal: true, content);
        try
        {
            Console.WriteLine($"native outer={dialog.Window!.Width}x{dialog.Window.Height}, expected={width}x{height}");
            Assert.AreEqual(width, dialog.Window.Width);
            Assert.AreEqual(height, dialog.Window.Height);
        }
        finally { dialog.Close(); }
    }

    [TestMethod]
    [DataRow(60d, 159d)]
    [DataRow(420d, 287d)]
    public void NativeDialogScrollViewerMaximumIsACap(double contentHeight, double expectedHeight)
    {
        using var scroll = new DrawingScrollViewer { MaxHeight = 200, Content = new DrawingBorder { Height = contentHeight } };
        using var styles = AntDesignStyles.Attach(scroll);
        var dialog = CreateDialog(modal: true, new DrawingStack { Children = { scroll } });
        try
        {
            Console.WriteLine($"content={contentHeight}, desired={scroll.DesiredSize.Height}, scrollableHeight={scroll.ScrollableExtent}, native outer={dialog.Window!.Height}, expected={expectedHeight}");
            Assert.AreEqual(expectedHeight, dialog.Window.Height);
        }
        finally { dialog.Close(); }
    }

    // Client width = view width + 2 × 24 padding; outer width adds the 16 DIP estimated frame.
    // A message box from a migrated application: 32 icon, 14 spacing, 440 text = 486 view, 534 client.
    [TestMethod]
    [DataRow(440d, 550d)] // wider than the default: follows the content (client 534)
    [DataRow(200d, 536d)] // narrower: stays at DefaultDialogWidth (client 520)
    public void NativeAutoWidthFollowsTheContentWithTheDefaultAsTheMinimum(double textWidth, double expectedWidth)
    {
        var dialog = CreateDialog(modal: true, MessageLike(textWidth));
        try
        {
            Console.WriteLine($"text={textWidth}, native outer={dialog.Window!.Width}, expected={expectedWidth}");
            Assert.AreEqual(expectedWidth, dialog.Window.Width);
            Assert.IsTrue(dialog.Window.Width - 16 >= Math.Max(520, 32 + 14 + textWidth + 48));
        }
        finally { dialog.Close(); }
    }

    [TestMethod]
    [DataRow("width", 364d)]    // explicit Width 300 wins over 800 wide content
    [DataRow("maximum", 564d)]  // MaxWidth 500 caps the natural width 800
    [DataRow("minimum", 804d)]  // MinWidth 740 lifts narrow content
    public void NativeExplicitWidthAndLimitsStillApply(string shape, double expectedWidth)
    {
        var view = new DrawingStack { Children = { new DrawingBorder { Width = shape == "minimum" ? 100 : 800, Height = 40 } } };
        if (shape == "width") view.Width = 300;
        if (shape == "maximum") view.MaxWidth = 500;
        if (shape == "minimum") view.MinWidth = 740;
        var dialog = CreateDialog(modal: true, view);
        try
        {
            Console.WriteLine($"shape={shape}, native outer={dialog.Window!.Width}, expected={expectedWidth}");
            Assert.AreEqual(expectedWidth, dialog.Window.Width);
        }
        finally { dialog.Close(); }
    }

    [TestMethod]
    public void NativeAutoWidthStaysInsideTheWorkArea()
    {
        // A single 3000 DIP line on a 1000 DIP wide work area: the window keeps 80 DIP inside it.
        var view = new DrawingStack { Children = { new DrawingBorder { Width = 3000, Height = 40 } } };
        var dialog = CreateDialog(modal: true, view, host => new WorkAreaDialogWindow(host, 1000));
        try
        {
            Console.WriteLine($"native outer={dialog.Window!.Width}, expected=920");
            Assert.AreEqual(920d, dialog.Window.Width);
        }
        finally { dialog.Close(); }
    }

    [TestMethod]
    public void NativeAutoWidthIsRefittedWhenTheContentWidens()
    {
        var text = new DrawingBorder { Width = 200, Height = 40 };
        var view = new DrawingStack { Orientation = Orientation.Horizontal, Spacing = 14, Children = { new DrawingBorder { Width = 32, Height = 32 }, text } };
        var dialog = CreateDialog(modal: true, view);
        try
        {
            var window = dialog.Window!;
            Assert.AreEqual(536d, window.Width);
            var scene = (DrawingScene)((DrawingContentView)window.Content!).Content!;
            scene.OnLoaded(); // mounted, as by the platform's content view
            scene.Measure(520, 200);
            scene.Arrange(new(0, 0, 520, 200));
            text.Width = 640; // e.g. a longer message bound after the window opened
            scene.UpdateLayout(); // the completed layout pass raises LayoutUpdated, which queues the refit
            // Without a UI dispatcher the queued refit runs on a pool thread: wait for it.
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (Math.Abs(window.Width - 750) > .5 && DateTime.UtcNow < deadline) Thread.Sleep(10);
            Console.WriteLine($"native outer after widening={window.Width}, expected=750");
            Assert.AreEqual(750d, window.Width); // 32 + 14 + 640 + 48 + 16
        }
        finally { dialog.Close(); }
    }

    private static DrawingStack MessageLike(double textWidth) => new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 14,
        Children = { new DrawingBorder { Width = 32, Height = 32 }, new DrawingBorder { Width = textWidth, Height = 60 } }
    };

    private sealed class WorkAreaDialogWindow(MxuiDialogHost host, double workArea) : NativeDialogWindow(host)
    {
        protected override double? GetWorkAreaWidth(Window window) => workArea;
    }

    private static NativeDialogWindow CreateDialog(bool modal, DrawingElement? content = null, Func<MxuiDialogHost, NativeDialogWindow>? create = null)
    {
        var options = new MxuiDialogOptions
        {
            IsMultiWindowSupported = static () => true,
            NativeDialogPresenter = new ClosingTestHost()
        };
        var host = new MxuiDialogHost(options);
        var dialog = create?.Invoke(host) ?? new NativeDialogWindow(host);
        dialog.Content = content ?? new DrawingTextBox { Width = 320, Height = 32 };

        if (modal) dialog.ShowDialog();
        else dialog.Show();
        return dialog;
    }

    private sealed class KeyboardTestApplication : MxuiApplication, IApplicationLifeCycle
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
        Task<bool> IApplicationLifeCycle.OnStarting() => OnStarting();
        Task<bool> IApplicationLifeCycle.OnStopping() => OnStopping();
        Task<bool> IApplicationLifeCycle.OnStopped() => OnStopped();
        void IApplicationLifeCycle.RequestShutdown() { }
    }

    private sealed class ClosingTestHost : INativeDialogPresenter, IViewHandler
    {
        public bool BlocksUntilClosed => false;
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;

        public void Show(IWindow dialog, IWindow? owner, bool modal) { }

        public void OnClosed(IWindow dialog, IWindow? owner, bool modal) { }
        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) { }
        public void DisconnectHandler() { }

        public bool Invoke(string command, object? args = null)
        {
            if (command != nameof(IWindow.Close) || VirtualView is not IWindow window) return false;

            var closing = new WindowClosingEventArgs(isCancelable: true);
            window.OnClosing(closing);
            if (!closing.Cancel) window.OnClosed(EventArgs.Empty);
            return true;
        }
    }
}
