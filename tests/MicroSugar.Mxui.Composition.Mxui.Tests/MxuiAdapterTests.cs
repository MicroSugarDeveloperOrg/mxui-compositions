using MicroSugar.Mxui;
using MicroSugar.Mxui.Composition;
using MicroSugar.Mxui.Composition.Ioc;
using MicroSugar.Mxui.Composition.Mvvm;
using MicroSugar.Mxui.Composition.Regions;
using MicroSugar.Mxui.Composition.Services.Dialogs;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

[assembly: DoNotParallelize]

namespace MicroSugar.Mxui.Composition.Mxui.Tests;

// ---------------------------------------------------------------- views and view models

public sealed class MessageView : DrawingStack
{
    public MessageView() => Children.Add(new DrawingTextBlock { Text = "Are you sure?" });
}

public sealed class MessageViewModel : BindableBase, IDialogAware
{
    public static MessageViewModel? Last { get; private set; }
    public MessageViewModel() => Last = this;

    public bool AllowClose { get; set; } = true;
    public string Title => "Question";
    public event Action<IDialogResult>? RequestClose;
    public bool CanCloseDialog() => AllowClose;
    public void OnDialogClosed() { }
    public void OnDialogOpened(IDialogParameters parameters) { }
    public void Answer(ButtonResult result) => RequestClose?.Invoke(new DialogResult(result));
}

public sealed class AsyncMessageViewModel : IDialogAwareAsync
{
    public string Title => "Question";
    public bool AllowClose { get; set; }
    public int Confirmations { get; private set; }
    public event Action<IDialogResult>? RequestClose;
    public bool CanCloseDialog() => throw new InvalidOperationException("The asynchronous guard should be used.");
    public ValueTask<bool> CanCloseDialogAsync()
    {
        Confirmations++;
        return ValueTask.FromResult(AllowClose);
    }

    public void OnDialogOpened(IDialogParameters parameters) { }
    public void OnDialogClosed() { }
    public void Answer(ButtonResult result) => RequestClose?.Invoke(new DialogResult(result));
}

public sealed class HomePage : DrawingStack { }
public sealed class DetailPage : DrawingStack { }

public sealed class PageViewModel : INavigationAware
{
    public int Visits { get; private set; }
    public void OnNavigatedTo(NavigationContext navigationContext) => Visits++;
    public bool IsNavigationTarget(NavigationContext navigationContext) => true;
    public void OnNavigatedFrom(NavigationContext navigationContext) { }
}

// ---------------------------------------------------------------- headless shell

/// <summary>A scene without a native window: the shell content plus one region.</summary>
public sealed class HeadlessShell : IDisposable
{
    private readonly IDisposable _styles;

    public HeadlessShell()
    {
        Region = new DrawingContentControl { Width = 800, Height = 600 };
        RegionManager.SetRegionName(Region, "Main");
        Root = new DrawingCanvas();
        Root.Children.Add(Region);
        Scene = new DrawingScene(null) { Content = Root, AnimationsEnabled = false };
        _styles = AntDesignStyles.Attach(Scene);
        Scene.OnLoaded();
        Scene.OnGotFocus(EventArgs.Empty);
        Layout();
    }

    public DrawingScene Scene { get; }
    public DrawingCanvas Root { get; }
    public DrawingContentControl Region { get; }

    public void Layout()
    {
        Scene.Measure(1280, 840);
        Scene.Arrange(new(0, 0, 1280, 840));
        Scene.UpdateLayout();
    }

    public void Settle()
    {
        Scene.Animations.Tick(TimeSpan.FromSeconds(1));
        Layout();
    }

    public void Dispose() => _styles.Dispose();
}

public sealed class HeadlessBootstrapper(HeadlessShell shell) : MxuiCompositionBootstrapper
{
    protected override void ConfigureDialogs(MxuiDialogOptions options)
    {
        options.OverlayTarget = () => shell.Root;
        options.IsMultiWindowSupported = () => false;
    }

    protected override void RegisterTypes(IContainerRegistry containerRegistry)
    {
        containerRegistry.RegisterDialog<MessageView, MessageViewModel>("Message");
        containerRegistry.RegisterDialog<MessageView, AsyncMessageViewModel>("AsyncMessage");
        containerRegistry.RegisterForNavigation<HomePage, PageViewModel>("Home");
        containerRegistry.RegisterForNavigation<DetailPage, PageViewModel>("Detail");
    }

    protected override object? CreateShell() => shell;
}

[TestClass]
public sealed class MxuiAdapterTests
{
    private HeadlessShell _shell = null!;
    private HeadlessBootstrapper _bootstrapper = null!;

    [TestInitialize]
    public void Start()
    {
        ContainerLocator.ResetContainer();
        ViewModelLocationProvider.Reset();
        _shell = new HeadlessShell(); // declares its region before the container exists
        _bootstrapper = new HeadlessBootstrapper(_shell);
        _bootstrapper.Run();
    }

    [TestCleanup]
    public void Stop() => _shell.Dispose();

    private IDialogService Dialogs => _bootstrapper.Container.Resolve<IDialogService>();


    [TestMethod]
    public void DefaultDialogIsASceneOverlay()
    {
        var window = _bootstrapper.Container.Resolve<IDialogWindow>();
        Assert.IsInstanceOfType<OverlayDialogWindow>(window);
        Assert.IsInstanceOfType<NativeDialogWindow>(_bootstrapper.Container.Resolve<IDialogWindow>(DialogWindowNames.Native));
    }

    [TestMethod]
    public void OverlayOpensModalWithViewTitleAndViewModel()
    {
        var window = ShowThrough<OverlayDialogWindow>(DialogWindowNames.Overlay, modal: true, out var result);

        Assert.IsTrue(window.IsOpen);
        Assert.IsTrue(window.Popup.IsModal);
        Assert.AreEqual("Question", window.Popup.Title);
        var view = (MessageView)window.Popup.Content!;
        Assert.AreSame(MessageViewModel.Last, view.DataContext);
        Assert.IsTrue(DrawingTree.GetVisualRoot(window.Popup) is DrawingScene, "the popup is mounted in the scene");

        MessageViewModel.Last!.Answer(ButtonResult.OK);
        _shell.Settle();

        Assert.IsFalse(window.IsOpen);
        Assert.AreEqual(ButtonResult.OK, result()!.Result);
    }

    [TestMethod]
    public void ShowIsANonModalOverlay()
    {
        var window = ShowThrough<OverlayDialogWindow>(DialogWindowNames.Overlay, modal: false, out _);
        Assert.IsTrue(window.IsOpen);
        Assert.IsFalse(window.Popup.IsModal);
    }

    [TestMethod]
    public void EscapeAsksCanCloseDialog()
    {
        var window = ShowThrough<OverlayDialogWindow>(DialogWindowNames.Overlay, modal: true, out var result);
        MessageViewModel.Last!.AllowClose = false;

        Assert.IsTrue(window.Popup.DismissFromKey(new KeyEventArgs(Key.Escape)));
        _shell.Settle();
        Assert.IsTrue(window.IsOpen, "CanCloseDialog=false keeps it open");
        Assert.IsNull(result());

        MessageViewModel.Last.AllowClose = true;
        window.Popup.DismissFromKey(new KeyEventArgs(Key.Escape));
        _shell.Settle();
        Assert.IsFalse(window.IsOpen);
        Assert.AreEqual(ButtonResult.None, result()!.Result);
    }

    [TestMethod]
    public void ThemeCloseIsCancelledByCanCloseDialog()
    {
        var window = ShowThrough<OverlayDialogWindow>(DialogWindowNames.Overlay, modal: true, out var result);
        MessageViewModel.Last!.AllowClose = false;

        window.Popup.Close(); // what the theme's close button does
        _shell.Settle();
        Assert.IsTrue(window.IsOpen, "the veto cancels the close");
        Assert.IsNull(result());

        MessageViewModel.Last.AllowClose = true;
        window.Popup.Close();
        _shell.Settle();
        Assert.IsFalse(window.IsOpen);
        Assert.AreEqual(ButtonResult.None, result()!.Result);
    }

    [TestMethod]
    public void AsyncGuardCanDeclineThemeCloseAndThenApproveEscape()
    {
        var context = new QueuedCloseContext();
        var service = new CapturingDialogService(_bootstrapper.Container, context);
        IDialogResult? result = null;
        service.ShowDialog("AsyncMessage", null, value => result = value);
        var window = (OverlayDialogWindow)service.LastWindow!;
        var viewModel = (AsyncMessageViewModel)window.DataContext!;
        _shell.Settle();

        window.Popup.Close();
        Assert.IsTrue(window.IsOpen, "the theme deferral remains open before confirmation");
        viewModel.Answer(ButtonResult.No);
        Assert.AreEqual(0, viewModel.Confirmations);
        context.Drain();
        _shell.Settle();
        Assert.IsTrue(window.IsOpen);
        Assert.IsNull(result);
        Assert.AreEqual(2, viewModel.Confirmations, "The declined theme close must not discard the pending No request.");

        viewModel.AllowClose = true;
        Assert.IsTrue(window.Popup.DismissFromKey(new KeyEventArgs(Key.Escape)));
        Assert.IsTrue(window.IsOpen);
        context.Drain();
        _shell.Settle();
        Assert.IsFalse(window.IsOpen);
        Assert.AreEqual(3, viewModel.Confirmations, "Escape starts a fresh confirmation after both declines.");
        Assert.AreEqual(ButtonResult.None, result!.Result);
    }

    [TestMethod]
    [DataRow(DialogWindowNames.Overlay)]
    [DataRow(DialogWindowNames.Native)]
    public void BlockingDialogDeliversCallbackBeforeReturning(string windowName)
    {
        var order = new List<string>();
        _bootstrapper.DialogOptions.BlockingDialogRunner = window => DialogModalLoop.Run(window, isClosed =>
        {
            Assert.IsFalse(isClosed());
            MessageViewModel.Last!.Answer(ButtonResult.Yes);
            _shell.Settle();
            Assert.IsTrue(isClosed());
            order.Add("Loop ended");
        });

        Dialogs.ShowDialogBlocking("Message", callback: result =>
        {
            Assert.AreEqual(ButtonResult.Yes, result.Result);
            order.Add("Callback");
        }, windowName: windowName);
        order.Add("Returned");

        CollectionAssert.AreEqual(new[] { "Callback", "Loop ended", "Returned" }, order);
    }

    [TestMethod]
    public void MissingBlockingLoopReportsTheAsyncAlternativeWithoutShowing()
    {
        var originalViewModel = MessageViewModel.Last;
        var error = Assert.ThrowsExactly<NotSupportedException>(() => Dialogs.ShowDialogBlocking("Message"));
        StringAssert.Contains(error.Message, "ShowDialogAsync");
        Assert.AreSame(originalViewModel, MessageViewModel.Last, "the unsupported call does not create a dialog");

        _bootstrapper.DialogOptions.BlockingDialogRunner = _ => Assert.Fail("An unavailable loop must not be started.");
        _bootstrapper.DialogOptions.BlockingDialogAvailability = () => false;
        Assert.ThrowsExactly<NotSupportedException>(() => Dialogs.ShowDialogBlocking("Message"));
        Assert.AreSame(originalViewModel, MessageViewModel.Last);
    }

    [TestMethod]
    [DataRow(DialogWindowNames.Overlay)]
    [DataRow(DialogWindowNames.Native)]
    public void NativeOnlyBlockingRunnerRejectsOverlayBeforeCreatingItsView(string windowName)
    {
        var options = _bootstrapper.DialogOptions;
        options.AllowBlockingOverlay = false;
        options.BlockingDialogRunner = _ => Assert.Fail("An overlay must not enter the native-only loop.");
        var originalViewModel = MessageViewModel.Last;

        var error = Assert.ThrowsExactly<NotSupportedException>(() =>
            Dialogs.ShowDialogBlocking("Message", windowName: windowName));
        StringAssert.Contains(error.Message, "ShowDialogAsync");
        Assert.AreSame(originalViewModel, MessageViewModel.Last);

        var window = (IBlockingDialogWindow)_bootstrapper.Container.Resolve<IDialogWindow>(windowName);
        Assert.IsFalse(window.SupportsBlockingDialog);
        Assert.ThrowsExactly<NotSupportedException>(window.ShowDialogBlocking);
    }

    [TestMethod]
    public void NativeOnlyBlockingRunnerStillSupportsIndependentWindows()
    {
        var options = _bootstrapper.DialogOptions;
        options.AllowBlockingOverlay = false;
        options.IsMultiWindowSupported = () => true;
        IDialogWindow? observed = null;
        options.BlockingDialogRunner = window => observed = window;
        var window = (NativeDialogWindow)_bootstrapper.Container.Resolve<IDialogWindow>(DialogWindowNames.Native);

        Assert.IsTrue(window.SupportsBlockingDialog);
        window.ShowDialogBlocking();

        Assert.AreSame(window, observed);
    }

    [TestMethod]
    [DataRow("message", 52, 164)]
    [DataRow("form", 160, 272)]
    [DataRow("scrolling", 1200, 760)]
    public void OverlaySetsAnUnspecifiedHeightOnFirstShow(string shape, int contentHeight, int expectedHeight)
    {
        var body = new DrawingStack();
        var count = shape == "form" ? 4 : shape == "scrolling" ? 12 : 1;
        for (var index = 0; index < count; index++)
            body.Children.Add(new DrawingBorder { Height = (double)contentHeight / count });
        var dialog = (OverlayDialogWindow)_bootstrapper.Container.Resolve<IDialogWindow>(DialogWindowNames.Overlay);
        dialog.Content = shape == "scrolling" ? new DrawingScrollViewer { Content = body } : body;
        var startsUnspecified = dialog.Popup.Height;
        dialog.ShowDialog();
        var initialHeight = dialog.Popup.Height;
        _shell.Settle();
        var visibleHeight = dialog.Popup.LayoutRect.Height;
        Console.WriteLine($"shape={shape}, viewport={_shell.Root.LayoutRect.Height}, initial={initialHeight}, settled={dialog.Popup.Height}, visible={visibleHeight}");
        Assert.IsTrue(double.IsNaN(startsUnspecified));
        Assert.AreEqual((double)expectedHeight, initialHeight, .001);
        Assert.AreEqual((double)expectedHeight, visibleHeight, .001);
        dialog.Close();
    }

    // Popup width = content width + 48 chrome; the viewport (shell root) is 1280 wide.
    [TestMethod]
    [DataRow("wide", 534d)]      // 32 icon + 14 spacing + 440 text: follows the content
    [DataRow("narrow", 520d)]    // stays at DefaultDialogWidth
    [DataRow("width", 348d)]     // explicit Width 300 wins over 800 wide content
    [DataRow("maximum", 548d)]   // MaxWidth 500 caps the natural width 800
    [DataRow("long", 1200d)]     // a 3000 DIP line stays 80 DIP inside the viewport
    public void OverlayAutoWidthFollowsTheContentWithinItsLimits(string shape, double expectedWidth)
    {
        var text = new DrawingBorder { Width = shape switch { "wide" => 440, "narrow" => 200, "long" => 2954, _ => 800 }, Height = 60 };
        var view = new DrawingStack { Orientation = Orientation.Horizontal, Spacing = 14, Children = { new DrawingBorder { Width = 32, Height = 32 }, text } };
        if (shape == "width") view.Width = 300;
        if (shape == "maximum") view.MaxWidth = 500;
        var dialog = (OverlayDialogWindow)_bootstrapper.Container.Resolve<IDialogWindow>(DialogWindowNames.Overlay);
        dialog.Content = view;
        dialog.ShowDialog();
        _shell.Settle();
        Console.WriteLine($"shape={shape}, popup={dialog.Popup.Width}, visible={dialog.Popup.LayoutRect.Width}, expected={expectedWidth}");
        Assert.AreEqual(expectedWidth, dialog.Popup.Width, .001);
        Assert.AreEqual(expectedWidth, dialog.Popup.LayoutRect.Width, .001);
        dialog.Close();
    }

    [TestMethod]
    public void OverlayAutoWidthIsRefittedWhenTheContentWidens()
    {
        var text = new DrawingBorder { Width = 200, Height = 60 };
        var view = new DrawingStack { Orientation = Orientation.Horizontal, Spacing = 14, Children = { new DrawingBorder { Width = 32, Height = 32 }, text } };
        var dialog = (OverlayDialogWindow)_bootstrapper.Container.Resolve<IDialogWindow>(DialogWindowNames.Overlay);
        dialog.Content = view;
        dialog.ShowDialog();
        _shell.Settle();
        Assert.AreEqual(520d, dialog.Popup.Width, .001);

        text.Width = 640; // e.g. a longer message bound after the dialog opened
        // Each pass: the layout pass raises LayoutUpdated (the refit sets the width); the hit test then
        // places popups, as every rendered frame does after layout.
        for (var pass = 0; pass < 2; pass++) { _shell.Settle(); _shell.Scene.HitTest(new(0, 0)); }
        Console.WriteLine($"popup after widening={dialog.Popup.Width}, visible={dialog.Popup.LayoutRect.Width}, expected=734");
        Assert.AreEqual(734d, dialog.Popup.Width, .001); // 32 + 14 + 640 + 48
        Assert.AreEqual(734d, dialog.Popup.LayoutRect.Width, .001);
        dialog.Close();
    }

    [TestMethod]
    public void OverlayStaysOpenWhenTheWindowLosesFocus()
    {
        var window = ShowThrough<OverlayDialogWindow>(DialogWindowNames.Overlay, modal: true, out var result);

        _shell.Scene.OnLostFocus(EventArgs.Empty); // the user switches to another application
        _shell.Settle();

        Assert.IsTrue(window.IsOpen, "a modal dialog is not dismissed by deactivation (WPF/Prism behaviour)");
        Assert.IsNull(result());

        _shell.Scene.OnGotFocus(EventArgs.Empty); // back to the application
        _shell.Scene.OnLostFocus(EventArgs.Empty);
        _shell.Scene.OnGotFocus(EventArgs.Empty);
        _shell.Settle();
        Assert.IsTrue(window.IsOpen);

        MessageViewModel.Last!.Answer(ButtonResult.Yes);
        _shell.Settle();
        Assert.IsFalse(window.IsOpen);
        Assert.AreEqual(ButtonResult.Yes, result()!.Result);
    }

    [TestMethod]
    public void OverlayOpensWhileTheWindowIsNotFocused()
    {
        _shell.Scene.OnLostFocus(EventArgs.Empty); // e.g. an instrument event raises a dialog while another app is active
        _shell.Settle();

        var window = ShowThrough<OverlayDialogWindow>(DialogWindowNames.Overlay, modal: true, out var result);

        Assert.IsTrue(window.IsOpen);
        Assert.IsNull(result());
    }

    [TestMethod]
    public void OverlayAnsweredWhileDroppedByTheSceneClosesWithItsResult()
    {
        var window = ShowThrough<OverlayDialogWindow>(DialogWindowNames.Overlay, modal: true, out var result);
        _shell.Scene.OnLostFocus(EventArgs.Empty); // dropped; put back on the next layout pass

        MessageViewModel.Last!.Answer(ButtonResult.No); // e.g. the view model closes itself on a timer
        _shell.Settle();

        Assert.IsFalse(window.IsOpen, "not put back after it was closed");
        Assert.AreEqual(ButtonResult.No, result()!.Result);
    }

    [TestMethod]
    public void NativeWindowFallsBackToOverlayOnSingleWindowPlatforms()
    {
        var window = ShowThrough<NativeDialogWindow>(DialogWindowNames.Native, modal: true, out var result);
        Assert.IsTrue(window.IsOverlayFallback);
        Assert.IsNull(window.Window);

        MessageViewModel.Last!.Answer(ButtonResult.Yes);
        _shell.Settle();
        Assert.AreEqual(ButtonResult.Yes, result()!.Result);
    }

    [TestMethod]
    public void DefaultWindowNameSwitchesAllDialogsToNative()
    {
        _bootstrapper.DialogOptions.DefaultWindowName = DialogWindowNames.Native;
        Assert.IsInstanceOfType<NativeDialogWindow>(_bootstrapper.Container.Resolve<IDialogWindow>());
    }

    [TestMethod]
    public void RegionDeclaredOnAContentControlNavigatesAndReusesViews()
    {
        var regions = _bootstrapper.Container.Resolve<IRegionManager>();
        Assert.IsTrue(regions.Regions.ContainsRegionWithName("Main"));

        NavigationResult? result = null;
        regions.RequestNavigate("Main", "Home", r => result = r);
        _shell.Layout();
        Assert.IsTrue(result!.Result);
        var home = (HomePage)_shell.Region.Content!;
        Assert.IsInstanceOfType<PageViewModel>(home.DataContext);

        regions.RequestNavigate("Main", "Detail");
        _shell.Layout();
        Assert.IsInstanceOfType<DetailPage>(_shell.Region.Content);
        Assert.IsNull(home.VisualParent, "the inactive view is detached");
        Assert.IsFalse(home.IsDisposed, "…but not disposed");

        regions.RequestNavigate("Main", "Home");
        _shell.Layout();
        Assert.AreSame(home, _shell.Region.Content, "navigating back reuses the same view");
        Assert.AreEqual(2, ((PageViewModel)home.DataContext!).Visits);
    }

    [TestMethod]
    public void RegionNameAttachedPropertyCreatesARegion()
    {
        var control = new DrawingContentControl();
        RegionManagerProperties.SetRegionName(control, "Side");
        Assert.AreEqual("Side", RegionManagerProperties.GetRegionName(control));
        Assert.IsTrue(_bootstrapper.Container.Resolve<IRegionManager>().Regions.ContainsRegionWithName("Side"));
    }

    [TestMethod]
    public void AutoWireViewModelSetsTheDataContext()
    {
        var page = new HomePage();
        ViewModelLocator.SetAutoWireViewModel(page, true);
        Assert.IsInstanceOfType<PageViewModel>(page.DataContext);
    }

    [TestMethod]
    public void BinderUsesDrawingElementDataContext()
    {
        var binder = _bootstrapper.Container.Resolve<IViewModelBinder>();
        Assert.IsInstanceOfType<MxuiViewModelBinder>(binder);
        var page = new DetailPage();
        binder.SetDataContext(page, "vm");
        Assert.AreEqual("vm", page.DataContext);
        Assert.AreEqual("vm", binder.GetDataContext(page));
    }

    /// <summary>Shows "Message" in the named window and returns that window.</summary>
    private T ShowThrough<T>(string windowName, bool modal, out Func<IDialogResult?> result) where T : class, IDialogWindow
    {
        IDialogResult? captured = null;
        var service = new CapturingDialogService(_bootstrapper.Container);
        if (modal) service.ShowDialog("Message", null, r => captured = r, windowName);
        else service.Show("Message", null, r => captured = r, windowName);
        _shell.Settle();
        result = () => captured;
        return (T)service.LastWindow!;
    }

    /// <summary>DialogService that remembers the window it created.</summary>
    private sealed class QueuedCloseContext : SynchronizationContext
    {
        private readonly Queue<(SendOrPostCallback Callback, object? State)> _posted = new();

        public override void Post(SendOrPostCallback callback, object? state) => _posted.Enqueue((callback, state));

        public void Drain()
        {
            while (_posted.TryDequeue(out var work)) work.Callback(work.State);
        }
    }

    private sealed class CapturingDialogService(IContainerProvider container, SynchronizationContext? uiContext = null)
        : DialogService(container, container.Resolve<ViewRegistry>(), container.Resolve<IViewModelBinder>(), uiContext)
    {
        public IDialogWindow? LastWindow { get; private set; }

        protected override IDialogWindow CreateDialogWindow(string? windowName) => LastWindow = base.CreateDialogWindow(windowName);
    }
}
