namespace MicroSugar.Mxui.Composition.Events;

/// <summary>Event without payload (Prism 8: <c>Prism.Events.PubSubEvent</c>).</summary>
public class PubSubEvent : EventBase
{
    public SubscriptionToken Subscribe(Action action) => Subscribe(action, ThreadOption.PublisherThread);

    public SubscriptionToken Subscribe(Action action, ThreadOption threadOption) => Subscribe(action, threadOption, false);

    public SubscriptionToken Subscribe(Action action, bool keepSubscriberReferenceAlive) => Subscribe(action, ThreadOption.PublisherThread, keepSubscriberReferenceAlive);

    public virtual SubscriptionToken Subscribe(Action action, ThreadOption threadOption, bool keepSubscriberReferenceAlive)
    {
        var reference = new DelegateReference(action, keepSubscriberReferenceAlive);
        EventSubscription subscription = threadOption switch
        {
            ThreadOption.PublisherThread => new EventSubscription(reference),
            ThreadOption.BackgroundThread => new BackgroundEventSubscription(reference),
            ThreadOption.UIThread => new DispatcherEventSubscription(reference, SynchronizationContext ?? throw EventAggregator.NoUiContext()),
            _ => new EventSubscription(reference),
        };
        return InternalSubscribe(subscription);
    }

    public virtual void Publish() => InternalPublish();

    public virtual void Unsubscribe(Action subscriber)
    {
        lock (Subscriptions)
        {
            var match = Subscriptions.OfType<EventSubscription>().FirstOrDefault(s => s.Action == subscriber);
            if (match is not null) Subscriptions.Remove(match);
        }
    }

    public virtual bool Contains(Action subscriber)
    {
        lock (Subscriptions) return Subscriptions.OfType<EventSubscription>().Any(s => s.Action == subscriber);
    }
}

/// <summary>Event with a payload (Prism 8: <c>Prism.Events.PubSubEvent&lt;TPayload&gt;</c>).</summary>
public class PubSubEvent<TPayload> : EventBase
{
    public SubscriptionToken Subscribe(Action<TPayload> action) => Subscribe(action, ThreadOption.PublisherThread);

    public SubscriptionToken Subscribe(Action<TPayload> action, Predicate<TPayload> filter) => Subscribe(action, ThreadOption.PublisherThread, false, filter);

    public SubscriptionToken Subscribe(Action<TPayload> action, ThreadOption threadOption) => Subscribe(action, threadOption, false);

    public SubscriptionToken Subscribe(Action<TPayload> action, bool keepSubscriberReferenceAlive) => Subscribe(action, ThreadOption.PublisherThread, keepSubscriberReferenceAlive);

    public SubscriptionToken Subscribe(Action<TPayload> action, ThreadOption threadOption, bool keepSubscriberReferenceAlive) => Subscribe(action, threadOption, keepSubscriberReferenceAlive, null);

    public virtual SubscriptionToken Subscribe(Action<TPayload> action, ThreadOption threadOption, bool keepSubscriberReferenceAlive, Predicate<TPayload>? filter)
    {
        var actionReference = new DelegateReference(action, keepSubscriberReferenceAlive);
        var filterReference = filter is null ? null : new DelegateReference(filter, keepSubscriberReferenceAlive);
        EventSubscription<TPayload> subscription = threadOption switch
        {
            ThreadOption.PublisherThread => new EventSubscription<TPayload>(actionReference, filterReference),
            ThreadOption.BackgroundThread => new BackgroundEventSubscription<TPayload>(actionReference, filterReference),
            ThreadOption.UIThread => new DispatcherEventSubscription<TPayload>(actionReference, filterReference, SynchronizationContext ?? throw EventAggregator.NoUiContext()),
            _ => new EventSubscription<TPayload>(actionReference, filterReference),
        };
        return InternalSubscribe(subscription);
    }

    public virtual void Publish(TPayload payload) => InternalPublish(payload);

    public virtual void Unsubscribe(Action<TPayload> subscriber)
    {
        lock (Subscriptions)
        {
            var match = Subscriptions.OfType<EventSubscription<TPayload>>().FirstOrDefault(s => s.Action == subscriber);
            if (match is not null) Subscriptions.Remove(match);
        }
    }

    public virtual bool Contains(Action<TPayload> subscriber)
    {
        lock (Subscriptions) return Subscriptions.OfType<EventSubscription<TPayload>>().Any(s => s.Action == subscriber);
    }
}

/// <summary>Prism 8: <c>Prism.Events.IEventAggregator</c>.</summary>
public interface IEventAggregator
{
    TEventType GetEvent<TEventType>() where TEventType : EventBase, new();
}

/// <summary>
/// Prism 8: <c>Prism.Events.EventAggregator</c>. Events are created on first use with <c>new()</c>
/// (no reflection). The UI context comes from the constructor argument, else from
/// <see cref="SynchronizationContext.Current"/> at construction time (as in Prism).
/// </summary>
public class EventAggregator : IEventAggregator
{
    private readonly Dictionary<Type, EventBase> _events = new();
    private readonly SynchronizationContext? _synchronizationContext;

    public EventAggregator() : this(null) { }

    public EventAggregator(SynchronizationContext? synchronizationContext) =>
        _synchronizationContext = synchronizationContext ?? SynchronizationContext.Current;

    public TEventType GetEvent<TEventType>() where TEventType : EventBase, new()
    {
        lock (_events)
        {
            if (_events.TryGetValue(typeof(TEventType), out var existing)) return (TEventType)existing;
            var created = new TEventType { SynchronizationContext = _synchronizationContext };
            _events[typeof(TEventType)] = created;
            return created;
        }
    }

    internal static InvalidOperationException NoUiContext() => new(
        "ThreadOption.UIThread needs a UI SynchronizationContext. Construct the EventAggregator on the UI thread or pass the context to its constructor.");
}
