using System.Collections.Concurrent;
using MicroSugar.Mxui.Composition.Ioc;
using MicroSugar.Mxui.Composition.Mvvm;
using MicroSugar.Mxui.Composition.Services.Dialogs;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.Composition.Mxui.Tests;

/// <summary>Native dialogs on a platform with several windows, without a real one.</summary>
[TestClass]
public sealed class NativeDialogModalityTests
{
    private sealed class Loop(bool nested) : MxuiDispatcherBase
    {
        private readonly int _thread = Environment.CurrentManagedThreadId;
        private readonly BlockingCollection<Action> _queue = new();
        public override bool IsInvokeRequired => Environment.CurrentManagedThreadId != _thread;
        protected override void Post(Action action) => _queue.Add(action);
        protected override bool CanPushFrame => nested;
        protected override void RunFrame(DispatcherFrame frame) { while (frame.Continue) _queue.Take()(); }
        internal void RunQueued() { while (_queue.TryTake(out var action)) action(); }
    }

    private sealed class App : MxuiApplication, IApplicationLifeCycle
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

    /// <summary>Shows, blocks and closes like a desktop window.</summary>
    private sealed class NativeWindow(bool modal) : IViewHandler
    {
        internal static readonly Dictionary<IWindow, IWindow?> BlockedBy = new();
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;
        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) { }
        public void DisconnectHandler() { }
        public bool Invoke(string command, object? args = null)
        {
            if (VirtualView is not IWindow window) return false;
            switch (command)
            {
                case nameof(IWindow.Show): window.OnShown(EventArgs.Empty); window.OnActivated(EventArgs.Empty); return true;
                case nameof(IWindow.Activate): return true;
                case WindowInputBlockRequest.Command when modal: BlockedBy[window] = ((WindowInputBlockRequest)args!).BlockedBy; return true;
                case nameof(IWindow.Close):
                    var closing = new WindowClosingEventArgs(isCancelable: true); window.OnClosing(closing);
                    if (!closing.Cancel) window.OnClosed(EventArgs.Empty);
                    return true;
                default: return false;
            }
        }
    }

    private Loop _loop = null!;
    private MxuiDialogOptions _options = null!;
    private Window _main = null!, _other = null!;

    private void Start(bool nested = true, bool modal = true)
    {
        NativeWindow.BlockedBy.Clear(); _loop = new Loop(nested);
        var app = new App();
        ApplicationBuilder.UseMxuiApp(() => app).Use(() => app).UseDispatcher(() => _loop).UseMultiWindow().Build();
        app.ViewHandlerProvider!.AppendViewHandler<Window>(() => new NativeWindow(modal));
        app.ViewHandlerProvider.AppendViewHandler<DrawingContentView>(() => new NativeWindow(false));
        _main = new Window(); _main.Show(); _other = new Window(); _other.Show();
        _options = new MxuiDialogOptions { OwnerWindow = () => _main };
    }

    private NativeDialogWindow Create(MxuiDialogOptions? options = null) => new(new MxuiDialogHost(options ?? _options)) { Content = new DrawingBorder { Width = 100, Height = 40 } };
    private static IWindow? BlockerOf(IWindow window) => NativeWindow.BlockedBy.GetValueOrDefault(window);

    [TestMethod]
    [Timeout(30000)]
    public void ShowDialogBlocksEveryWindowAndReturnsAfterClosing()
    {
        Start(); var dialog = Create(); var order = new List<string>(); dialog.Closed += (_, _) => order.Add("closed");
        _loop.InvokeLater(() =>
        {
            Assert.AreSame(dialog.Window, BlockerOf(_main)); Assert.AreSame(dialog.Window, BlockerOf(_other)); Assert.AreSame(_main, dialog.Window!.Owner);
            order.Add("open"); dialog.Close();
        });
        dialog.ShowDialog(); order.Add("returned");
        CollectionAssert.AreEqual(new[] { "open", "closed", "returned" }, order);
        Assert.IsNull(BlockerOf(_main)); Assert.IsNull(BlockerOf(_other));
    }

    [TestMethod]
    [Timeout(30000)]
    public void AModelessDialogNeitherBlocksNorWaits()
    {
        Start(); var dialog = Create(); dialog.Show();
        Assert.IsTrue(dialog.Window!.IsVisible); Assert.IsNull(BlockerOf(_main)); dialog.Close(); Assert.IsNull(BlockerOf(_main));
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task AnAwaitedDialogNeverWaitsInsideTheCall()
    {
        Start(); ContainerLocator.ResetContainer(); ViewModelLocationProvider.Reset();
        var bootstrapper = new Bootstrapper(() => _main); bootstrapper.Run(); var dialogs = bootstrapper.Container.Resolve<IDialogService>();
        var result = dialogs.ShowDialogAsync("Message", windowName: DialogWindowNames.Native);
        Assert.IsFalse(result.IsCompleted, "The call returned while the dialog is open."); Assert.IsNotNull(BlockerOf(_main));
        MessageViewModel.Last!.Answer(ButtonResult.Yes);
        Assert.AreEqual(ButtonResult.Yes, (await result).Result); Assert.IsNull(BlockerOf(_main));

        // The same dialog waits when it is not awaited.
        ButtonResult? answer = null; _loop.InvokeLater(() => MessageViewModel.Last!.Answer(ButtonResult.No));
        dialogs.ShowDialog("Message", null, value => answer = value.Result, DialogWindowNames.Native); Assert.AreEqual(ButtonResult.No, answer);
    }

    private sealed class Bootstrapper(Func<IWindow> owner) : MxuiCompositionBootstrapper
    {
        protected override void ConfigureDialogs(MxuiDialogOptions options) => options.OwnerWindow = owner;
        protected override void RegisterTypes(IContainerRegistry containerRegistry) => containerRegistry.RegisterDialog<MessageView, MessageViewModel>("Message");
        protected override object? CreateShell() => null;
    }

    [TestMethod]
    [Timeout(30000)]
    public void BlockingCallsNeedNoRegistration()
    {
        Start(); var dialog = Create(); Assert.IsTrue(dialog.SupportsBlockingDialog);
        _loop.InvokeLater(dialog.Close); dialog.ShowDialogBlocking(); Assert.IsFalse(dialog.Window!.IsVisible && dialog.Window.IsDialog);
        Start(nested: false); dialog = Create(); Assert.IsFalse(dialog.SupportsBlockingDialog); Assert.ThrowsExactly<NotSupportedException>(dialog.ShowDialogBlocking);
    }

    [TestMethod]
    [Timeout(30000)]
    public void APlatformWithoutNestedMessagesReturnsWhenTheDialogIsOpen()
    {
        Start(nested: false); var dialog = Create(); dialog.ShowDialog();
        Assert.AreSame(dialog.Window, BlockerOf(_main)); dialog.Close(); Assert.IsNull(BlockerOf(_main));
    }

    [TestMethod]
    [Timeout(30000)]
    public void APlatformWithoutModalWindowsStillProtectsTheOwnersContent()
    {
        Start(modal: false); var content = new DrawingBorder(); _main.Content = new DrawingContentView(new DrawingScene(null) { Content = content });
        var dialog = Create(); _loop.InvokeLater(() => { Assert.IsFalse(content.IsHitTestVisible); dialog.Close(); });
        dialog.ShowDialog(); Assert.IsTrue(content.IsHitTestVisible);
    }

    [TestMethod]
    [Timeout(30000)]
    public void NestedDialogsReturnInOrder()
    {
        Start(); var outer = Create(); var inner = Create(new MxuiDialogOptions { OwnerWindow = () => outer.Window }); var order = new List<string>();
        _loop.InvokeLater(() =>
        {
            _loop.InvokeLater(() => { Assert.AreSame(inner.Window, BlockerOf(outer.Window!)); inner.Close(); });
            inner.ShowDialog(); order.Add("inner"); Assert.AreSame(outer.Window, BlockerOf(_main)); Assert.IsNull(BlockerOf(outer.Window!)); outer.Close();
        });
        outer.ShowDialog(); order.Add("outer"); CollectionAssert.AreEqual(new[] { "inner", "outer" }, order); Assert.IsNull(BlockerOf(_main));
    }
}

internal static class LoopExtensions
{
    internal static void InvokeLater(this IMxuiDispatcher dispatcher, Action action) => dispatcher.Post(action);
}
