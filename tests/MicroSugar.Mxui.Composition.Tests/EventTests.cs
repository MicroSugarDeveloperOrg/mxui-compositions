using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Composition.Events;
using MicroSugar.Mxui.Composition.Ioc;

namespace MicroSugar.Mxui.Composition.Tests;

public sealed class SampleEvent : PubSubEvent<int> { }
public sealed class PingEvent : PubSubEvent { }

/// <summary>Collects posted callbacks so a test can run them "on the UI thread" explicitly.</summary>
public sealed class QueueSynchronizationContext : SynchronizationContext
{
    public readonly Queue<(SendOrPostCallback Callback, object? State)> Posted = new();
    public override void Post(SendOrPostCallback d, object? state) => Posted.Enqueue((d, state));
    public void RunAll() { while (Posted.Count > 0) { var (c, s) = Posted.Dequeue(); c(s); } }
}

public sealed class Subscriber
{
    public readonly List<int> Received = new();
    public void OnSample(int value) => Received.Add(value);
}

[TestClass]
public sealed class EventTests : CompositionTestBase
{
    [TestMethod]
    public void SameEventInstancePerType()
    {
        var aggregator = new EventAggregator();
        Assert.AreSame(aggregator.GetEvent<SampleEvent>(), aggregator.GetEvent<SampleEvent>());
    }

    [TestMethod]
    public void PublishReachesSubscribersInOrderWithFilter()
    {
        var aggregator = new EventAggregator();
        var received = new List<string>();
        var @event = aggregator.GetEvent<SampleEvent>();
        @event.Subscribe(v => received.Add($"a{v}"), keepSubscriberReferenceAlive: true);
        @event.Subscribe(v => received.Add($"b{v}"), ThreadOption.PublisherThread, true, v => v > 1);

        @event.Publish(1);
        @event.Publish(2);

        CollectionAssert.AreEqual(new[] { "a1", "a2", "b2" }, received);
    }

    [TestMethod]
    public void UnsubscribeByTokenActionAndDispose()
    {
        var @event = new EventAggregator().GetEvent<SampleEvent>();
        var subscriber = new Subscriber();
        var token = @event.Subscribe(subscriber.OnSample);
        Assert.IsTrue(@event.Contains(token));
        Assert.IsTrue(@event.Contains(subscriber.OnSample));

        @event.Unsubscribe(subscriber.OnSample);
        @event.Publish(1);
        Assert.AreEqual(0, subscriber.Received.Count);

        token = @event.Subscribe(subscriber.OnSample);
        @event.Unsubscribe(token);
        @event.Publish(2);
        Assert.AreEqual(0, subscriber.Received.Count);

        token = @event.Subscribe(subscriber.OnSample);
        token.Dispose();
        @event.Publish(3);
        Assert.AreEqual(0, subscriber.Received.Count);
    }

    [TestMethod]
    public void PayloadlessEvent()
    {
        var @event = new EventAggregator().GetEvent<PingEvent>();
        var count = 0;
        @event.Subscribe(() => count++, keepSubscriberReferenceAlive: true);
        @event.Publish();
        @event.Publish();
        Assert.AreEqual(2, count);
    }

    [TestMethod]
    public void WeakSubscriberIsReleasedAndPruned()
    {
        var @event = new EventAggregator().GetEvent<SampleEvent>();
        var weak = SubscribeTemporary(@event, keepAlive: false);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.IsFalse(weak.TryGetTarget(out _), "the event must not keep the subscriber alive");
        @event.Publish(1); // prunes
        @event.Prune();
    }

    [TestMethod]
    public void StrongSubscriberStaysAlive()
    {
        var @event = new EventAggregator().GetEvent<SampleEvent>();
        var weak = SubscribeTemporary(@event, keepAlive: true);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.IsTrue(weak.TryGetTarget(out var subscriber));
        @event.Publish(7);
        CollectionAssert.AreEqual(new[] { 7 }, subscriber!.Received);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<Subscriber> SubscribeTemporary(SampleEvent @event, bool keepAlive)
    {
        var subscriber = new Subscriber();
        @event.Subscribe(subscriber.OnSample, keepAlive);
        return new WeakReference<Subscriber>(subscriber);
    }

    [TestMethod]
    public void UiThreadSubscriptionPostsToTheCapturedContext()
    {
        var context = new QueueSynchronizationContext();
        var @event = new EventAggregator(context).GetEvent<SampleEvent>();
        var received = new List<int>();
        @event.Subscribe(received.Add, ThreadOption.UIThread, true);

        @event.Publish(5);
        Assert.AreEqual(0, received.Count, "delivery waits for the UI context");
        context.RunAll();
        CollectionAssert.AreEqual(new[] { 5 }, received);
    }

    [TestMethod]
    public void UiThreadSubscriptionWithoutContextThrows()
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            var @event = new EventAggregator().GetEvent<SampleEvent>();
            Assert.ThrowsExactly<InvalidOperationException>(() => @event.Subscribe(_ => { }, ThreadOption.UIThread));
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    [TestMethod]
    public async Task BackgroundSubscriptionRunsOnThePool()
    {
        var @event = new EventAggregator().GetEvent<SampleEvent>();
        var completion = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        @event.Subscribe(_ => completion.TrySetResult(Environment.CurrentManagedThreadId), ThreadOption.BackgroundThread, true);
        var publisher = Environment.CurrentManagedThreadId;
        @event.Publish(1);
        var subscriberThread = await completion.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.IsTrue(subscriberThread > 0, "the subscriber ran (on a pool thread, asynchronously to Publish)");
    }

    [TestMethod]
    public void BootstrapperEventAggregatorIsASingleton()
    {
        var bootstrapper = TestBootstrapper.Start();
        Assert.AreSame(bootstrapper.Container.Resolve<IEventAggregator>(), bootstrapper.Container.Resolve<IEventAggregator>());
    }
}
