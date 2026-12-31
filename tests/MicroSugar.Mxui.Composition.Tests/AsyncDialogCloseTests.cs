using System.Collections.Concurrent;
using MicroSugar.Mxui.Composition.Ioc;
using MicroSugar.Mxui.Composition.Services.Dialogs;

namespace MicroSugar.Mxui.Composition.Tests;

public sealed class AsyncConfirmDialogView : FakeView, IDialogAwareAsync
{
    public string Title => "Async confirmation";
    public TaskCompletionSource<bool> Choice { get; set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public int Confirmations { get; private set; }
    public bool Closed { get; private set; }
    public SynchronizationContext? GuardContext { get; private set; }
    public event Action<IDialogResult>? RequestClose;

    public bool CanCloseDialog() => throw new InvalidOperationException("The asynchronous guard should be used.");
    public ValueTask<bool> CanCloseDialogAsync()
    {
        Confirmations++;
        GuardContext = SynchronizationContext.Current;
        return new ValueTask<bool>(Choice.Task);
    }

    public void OnDialogOpened(IDialogParameters parameters) { }
    public void OnDialogClosed() => Closed = true;
    public void Close(ButtonResult result, IDialogParameters? parameters = null) =>
        RequestClose?.Invoke(new DialogResult(result, parameters ?? new DialogParameters()));
}

[TestClass]
public sealed class AsyncDialogCloseTests : CompositionTestBase
{
    [TestMethod]
    public void PendingConfirmationCoalescesRequestsAndKeepsLastResult()
    {
        using var context = new TestUiContext();
        var order = new List<string>();
        var (window, view) = Open(context, result =>
        {
            Assert.AreEqual(ButtonResult.Cancel, result.Result);
            Assert.AreEqual(42, result.Parameters.GetValue<int>("Id"));
            order.Add("Callback");
        });
        window.Closed += (_, _) => { Assert.IsTrue(view.Closed); order.Add("Closed"); };

        view.Close(ButtonResult.Yes, new DialogParameters { { "Id", 21 } });
        view.Close(ButtonResult.No);
        window.Close();
        Assert.AreEqual(0, view.Confirmations, "asking is queued after the Closing event unwinds");
        Assert.IsNull(window.Result);
        context.RunNext();

        Assert.IsTrue(window.IsOpen);
        Assert.AreEqual(1, view.Confirmations);
        Assert.AreSame(context, view.GuardContext);
        view.Close(ButtonResult.Cancel, new DialogParameters { { "Id", 42 } });
        window.Close();

        view.Choice.SetResult(true);
        context.WaitForPost();
        Assert.IsTrue(window.IsOpen, "approval still waits for the UI thread");
        context.RunReady();
        Assert.IsFalse(window.IsOpen);
        Assert.AreEqual(1, view.Confirmations);
        CollectionAssert.AreEqual(new[] { "Callback", "Closed" }, order);
        Assert.IsNull(window.Content);
    }

    [TestMethod]
    public void ApprovedTitleBarCloseUsesResultRequestedWhileWaiting()
    {
        using var context = new TestUiContext();
        IDialogResult? observed = null;
        var (window, view) = Open(context, result => observed = result);
        window.Close();
        context.RunNext();
        view.Close(ButtonResult.OK);
        Assert.IsNull(window.Result);
        view.Choice.SetResult(true);
        context.RunNext();

        Assert.AreEqual(ButtonResult.OK, observed!.Result);
        Assert.AreEqual(1, view.Confirmations);
        Assert.IsFalse(window.IsOpen);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DeclinedOrFailedConfirmationAsksAgainForLatestRequest(bool fail)
    {
        using var context = new TestUiContext();
        IDialogResult? observed = null;
        var (window, view) = Open(context, result => observed = result);
        window.Close();
        context.RunNext();
        var first = view.Choice;
        view.Choice = new(TaskCreationOptions.RunContinuationsAsynchronously);
        view.Close(ButtonResult.No);
        view.Close(ButtonResult.Yes, new DialogParameters { { "Id", 42 } });
        window.Close(); // No result: must not erase the pending request.
        if (fail) first.SetException(new InvalidOperationException("Confirmation failed."));
        else first.SetResult(false);
        context.RunNext();

        Assert.IsTrue(window.IsOpen);
        Assert.IsNull(window.Result);
        Assert.IsNull(observed);
        Assert.AreEqual(1, view.Confirmations);
        Assert.IsTrue(context.HasPendingWork, "The latest request needs its own confirmation.");
        context.RunNext();
        Assert.AreEqual(2, view.Confirmations);
        Assert.AreSame(context, view.GuardContext);
        Assert.IsNull(window.Result);
        view.Choice.SetResult(true);
        context.RunNext();

        Assert.IsFalse(window.IsOpen);
        Assert.AreEqual(ButtonResult.Yes, observed!.Result);
        Assert.AreEqual(42, observed.Parameters.GetValue<int>("Id"));
        Assert.AreEqual(2, view.Confirmations);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ClosedWindowDiscardsPendingResultAndLateDecision(bool approve)
    {
        using var context = new TestUiContext();
        var callbacks = 0;
        var (window, view) = Open(context, _ => callbacks++);
        window.Close();
        context.RunNext();
        view.Close(ButtonResult.Yes);
        window.Closing += (_, args) => args.Cancel = false; // Host forces closure.
        window.Close();
        Assert.IsTrue(view.Closed);
        view.Choice.SetResult(approve);
        context.RunNext();

        Assert.AreEqual(1, callbacks);
        Assert.AreEqual(ButtonResult.None, window.Result!.Result);
        Assert.AreEqual(2, window.CloseAttempts);
        Assert.AreEqual(1, view.Confirmations);
        Assert.IsFalse(context.HasPendingWork);
    }


    [TestMethod]
    public void DeclinedRequestDoesNotBecomeResultForLaterTitleBarClose()
    {
        using var context = new TestUiContext();
        IDialogResult? observed = null;
        var (window, view) = Open(context, result => observed = result);
        view.Close(ButtonResult.Yes);
        context.RunNext();
        view.Choice.SetResult(false);
        context.RunNext();

        Assert.IsTrue(window.IsOpen);
        Assert.IsFalse(view.Closed);
        Assert.IsNull(observed);
        Assert.IsNull(window.Result);

        view.Choice = new(TaskCreationOptions.RunContinuationsAsynchronously);
        view.Choice.SetResult(true);
        window.Close();
        context.RunNext(); // confirmation completes immediately, but replay is still queued
        Assert.IsTrue(window.IsOpen);
        context.RunNext();
        Assert.AreEqual(2, view.Confirmations);
        Assert.AreEqual(ButtonResult.None, observed!.Result);
    }

    [TestMethod]
    public void AnotherClosingHandlerCanVetoReplayWithoutLeakingTheResult()
    {
        using var context = new TestUiContext();
        IDialogResult? observed = null;
        var (window, view) = Open(context, result => observed = result);
        window.Closing += (_, args) => { if (window.CloseAttempts == 1) args.Cancel = true; };
        view.Choice.SetResult(true);

        view.Close(ButtonResult.Yes);
        context.RunNext();
        context.RunNext();
        Assert.IsTrue(window.IsOpen);
        Assert.IsNull(window.Result);
        Assert.IsNull(observed);

        window.Close();
        context.RunNext();
        context.RunNext();
        Assert.AreEqual(ButtonResult.None, observed!.Result);
    }

    [TestMethod]
    public void RequestCloseAsksBeforeCallingThePlatformClose()
    {
        using var context = new TestUiContext();
        IDialogResult? observed = null;
        var (window, view) = Open(context, result => observed = result);
        view.Close(ButtonResult.Yes);
        Assert.AreEqual(0, window.CloseAttempts);
        context.RunNext();
        view.Choice.SetResult(false);
        context.RunNext();
        Assert.AreEqual(0, window.CloseAttempts, "an unapproved request must not touch native Close");
        Assert.IsTrue(window.IsOpen);
        Assert.IsNull(observed);
    }

    [TestMethod]
    public void FailedConfirmationKeepsDialogAvailableForRetry()
    {
        using var context = new TestUiContext();
        IDialogResult? observed = null;
        var (window, view) = Open(context, result => observed = result);
        window.Close();
        context.RunNext();
        view.Choice.SetException(new InvalidOperationException("Confirmation failed."));
        context.RunNext();
        Assert.IsTrue(window.IsOpen);
        Assert.IsNull(observed);

        view.Choice = new(TaskCreationOptions.RunContinuationsAsynchronously);
        view.Choice.SetResult(true);
        view.Close(ButtonResult.OK);
        context.RunNext();
        context.RunNext();
        Assert.AreEqual(ButtonResult.OK, observed!.Result);
    }

    private static (FakeDialogWindow Window, AsyncConfirmDialogView View) Open(TestUiContext context, Action<IDialogResult> closed)
    {
        var bootstrapper = new AsyncDialogBootstrapper(context)
        {
            Register = registry => registry.RegisterDialog<AsyncConfirmDialogView>(),
        };
        bootstrapper.Run();
        var dialogs = bootstrapper.Container.Resolve<IDialogService>();
        dialogs.ShowDialog(nameof(AsyncConfirmDialogView), null, closed);
        var window = FakeDialogWindow.Created.Last();
        return (window, (AsyncConfirmDialogView)window.Content!);
    }

    private sealed class AsyncDialogBootstrapper(SynchronizationContext context) : TestBootstrapper
    {
        protected override SynchronizationContext CreateUiSynchronizationContext() => context;
    }

    private sealed class TestUiContext : SynchronizationContext, IDisposable
    {
        private readonly ConcurrentQueue<(SendOrPostCallback Callback, object? State)> _queue = new();
        private readonly SemaphoreSlim _ready = new(0);

        public override void Post(SendOrPostCallback callback, object? state)
        {
            _queue.Enqueue((callback, state));
            _ready.Release();
        }

        public bool HasPendingWork => !_queue.IsEmpty;

        public void WaitForPost() => Assert.IsTrue(_ready.Wait(TimeSpan.FromSeconds(5)), "Expected work on the UI context.");

        public void RunReady()
        {
            Assert.IsTrue(_queue.TryDequeue(out var work));
            work.Callback(work.State);
        }

        public void RunNext()
        {
            WaitForPost();
            RunReady();
        }

        public void Dispose() => _ready.Dispose();
    }
}
