using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.Composition.Events;

/// <summary>Where a subscriber is called (Prism 8: <c>Prism.Events.ThreadOption</c>).</summary>
public enum ThreadOption
{
    /// <summary>On the publisher's thread.</summary>
    PublisherThread,
    /// <summary>Posted to the UI <see cref="SynchronizationContext"/> captured by the <see cref="EventAggregator"/>.</summary>
    UIThread,
    /// <summary>On a thread-pool thread.</summary>
    BackgroundThread,
}

/// <summary>Identifies a subscription; disposing it unsubscribes (Prism 8: <c>SubscriptionToken</c>).</summary>
public sealed class SubscriptionToken : IEquatable<SubscriptionToken>, IDisposable
{
    private readonly Guid _token = Guid.NewGuid();
    private Action<SubscriptionToken>? _unsubscribeAction;

    public SubscriptionToken(Action<SubscriptionToken> unsubscribeAction) => _unsubscribeAction = unsubscribeAction;

    public bool Equals(SubscriptionToken? other) => other is not null && _token == other._token;
    public override bool Equals(object? obj) => ReferenceEquals(this, obj) || obj is SubscriptionToken other && Equals(other);
    public override int GetHashCode() => _token.GetHashCode();

    public void Dispose()
    {
        var action = Interlocked.Exchange(ref _unsubscribeAction, null);
        action?.Invoke(this);
    }
}

/// <summary>A delegate held strongly or weakly (Prism 8: <c>IDelegateReference</c>).</summary>
public interface IDelegateReference
{
    Delegate? Target { get; }
}

/// <summary>
/// Holds a delegate without keeping its target object alive (unless <c>keepReferenceAlive</c>).
/// <para>
/// Prism rebuilds the delegate from a <c>MethodInfo</c>, which needs reflection metadata under NativeAOT.
/// Here the delegate is stored in a <see cref="ConditionalWeakTable{TKey,TValue}"/> keyed by its target:
/// the table keeps the delegate exactly as long as the target is alive, with no reflection.
/// Same caveat as Prism: a lambda whose closure is referenced only by the delegate is collected at once —
/// use <c>keepSubscriberReferenceAlive: true</c> for such subscriptions.
/// </para>
/// </summary>
public sealed class DelegateReference : IDelegateReference
{
    private readonly Delegate? _strong;
    private readonly WeakReference<object>? _weakTarget;
    private readonly ConditionalWeakTable<object, Delegate>? _holder;

    public DelegateReference(Delegate @delegate, bool keepReferenceAlive)
    {
        if (@delegate is null) throw new ArgumentNullException(nameof(@delegate));
        if (keepReferenceAlive || @delegate.Target is null)
        {
            _strong = @delegate;
            return;
        }
        _weakTarget = new WeakReference<object>(@delegate.Target);
        _holder = new ConditionalWeakTable<object, Delegate>();
        _holder.Add(@delegate.Target, @delegate);
    }

    public Delegate? Target
    {
        get
        {
            if (_strong is not null) return _strong;
            return _weakTarget!.TryGetTarget(out var target) && _holder!.TryGetValue(target, out var @delegate) ? @delegate : null;
        }
    }

    /// <summary>True when the referenced delegate equals <paramref name="delegate"/> (same target and method).</summary>
    public bool TargetEquals(Delegate? @delegate) => Target is { } current ? current.Equals(@delegate) : @delegate is null;
}

/// <summary>A subscription that can produce its execution strategy (Prism 8: <c>IEventSubscription</c>).</summary>
public interface IEventSubscription
{
    SubscriptionToken SubscriptionToken { get; set; }

    /// <summary>The action to run on publish, or null when the subscriber has been collected.</summary>
    Action<object?[]>? GetExecutionStrategy();
}

/// <summary>Base class for events managed by the <see cref="IEventAggregator"/> (Prism 8: <c>EventBase</c>).</summary>
public abstract class EventBase
{
    private readonly List<IEventSubscription> _subscriptions = new();

    /// <summary>Context used for <see cref="ThreadOption.UIThread"/> subscriptions.</summary>
    public SynchronizationContext? SynchronizationContext { get; set; }

    protected ICollection<IEventSubscription> Subscriptions => _subscriptions;

    protected virtual SubscriptionToken InternalSubscribe(IEventSubscription eventSubscription)
    {
        if (eventSubscription is null) throw new ArgumentNullException(nameof(eventSubscription));
        eventSubscription.SubscriptionToken = new SubscriptionToken(Unsubscribe);
        lock (_subscriptions) _subscriptions.Add(eventSubscription);
        return eventSubscription.SubscriptionToken;
    }

    protected virtual void InternalPublish(params object?[] arguments)
    {
        foreach (var execute in PruneAndReturnStrategies()) execute(arguments);
    }

    public virtual void Unsubscribe(SubscriptionToken token)
    {
        lock (_subscriptions)
        {
            var subscription = _subscriptions.FirstOrDefault(s => s.SubscriptionToken.Equals(token));
            if (subscription is not null) _subscriptions.Remove(subscription);
        }
    }

    public virtual bool Contains(SubscriptionToken token)
    {
        lock (_subscriptions) return _subscriptions.Any(s => s.SubscriptionToken.Equals(token));
    }

    /// <summary>Removes subscriptions whose subscriber has been garbage collected.</summary>
    public virtual void Prune()
    {
        lock (_subscriptions)
            for (var i = _subscriptions.Count - 1; i >= 0; i--)
                if (_subscriptions[i].GetExecutionStrategy() is null) _subscriptions.RemoveAt(i);
    }

    private List<Action<object?[]>> PruneAndReturnStrategies()
    {
        var strategies = new List<Action<object?[]>>();
        lock (_subscriptions)
        {
            for (var i = _subscriptions.Count - 1; i >= 0; i--)
            {
                var strategy = _subscriptions[i].GetExecutionStrategy();
                if (strategy is null) _subscriptions.RemoveAt(i);
                else strategies.Add(strategy);
            }
        }
        strategies.Reverse(); // subscription order
        return strategies;
    }
}

/// <summary>Event subscription called on the publisher's thread (Prism 8: <c>EventSubscription</c>).</summary>
public class EventSubscription : IEventSubscription
{
    private readonly IDelegateReference _action;

    public EventSubscription(IDelegateReference actionReference)
    {
        _action = actionReference ?? throw new ArgumentNullException(nameof(actionReference));
        if (actionReference.Target is not global::System.Action) throw new ArgumentException("The delegate must be an Action.", nameof(actionReference));
    }

    public Action? Action => (Action?)_action.Target;
    public SubscriptionToken SubscriptionToken { get; set; } = null!;

    public virtual Action<object?[]>? GetExecutionStrategy()
    {
        var action = Action;
        return action is null ? null : _ => InvokeAction(action);
    }

    public virtual void InvokeAction(Action action) => action();
}

/// <summary>Payload event subscription with an optional filter (Prism 8: <c>EventSubscription&lt;T&gt;</c>).</summary>
public class EventSubscription<TPayload> : IEventSubscription
{
    private readonly IDelegateReference _action;
    private readonly IDelegateReference? _filter;

    public EventSubscription(IDelegateReference actionReference, IDelegateReference? filterReference)
    {
        _action = actionReference ?? throw new ArgumentNullException(nameof(actionReference));
        if (actionReference.Target is not global::System.Action<TPayload>) throw new ArgumentException("The delegate must be an Action<TPayload>.", nameof(actionReference));
        if (filterReference is not null && filterReference.Target is not global::System.Predicate<TPayload>)
            throw new ArgumentException("The filter must be a Predicate<TPayload>.", nameof(filterReference));
        _filter = filterReference;
    }

    public Action<TPayload>? Action => (Action<TPayload>?)_action.Target;
    public Predicate<TPayload>? Filter => (Predicate<TPayload>?)_filter?.Target;
    public SubscriptionToken SubscriptionToken { get; set; } = null!;

    public virtual Action<object?[]>? GetExecutionStrategy()
    {
        var action = Action;
        if (action is null) return null;
        Predicate<TPayload>? filter = null;
        if (_filter is not null)
        {
            filter = Filter;
            if (filter is null) return null; // filter's owner was collected
        }
        return arguments =>
        {
            var payload = arguments is { Length: > 0 } && arguments[0] is TPayload typed ? typed : default!;
            if (filter is null || filter(payload)) InvokeAction(action, payload);
        };
    }

    public virtual void InvokeAction(Action<TPayload> action, TPayload argument) => action(argument);
}

/// <summary>Posts to a <see cref="System.Threading.SynchronizationContext"/> (Prism 8: <c>DispatcherEventSubscription</c>).</summary>
public class DispatcherEventSubscription : EventSubscription
{
    private readonly SynchronizationContext _context;
    public DispatcherEventSubscription(IDelegateReference actionReference, SynchronizationContext context) : base(actionReference) => _context = context;
    public override void InvokeAction(Action action) => _context.Post(_ => action(), null);
}

/// <inheritdoc cref="DispatcherEventSubscription"/>
public class DispatcherEventSubscription<TPayload> : EventSubscription<TPayload>
{
    private readonly SynchronizationContext _context;
    public DispatcherEventSubscription(IDelegateReference actionReference, IDelegateReference? filterReference, SynchronizationContext context)
        : base(actionReference, filterReference) => _context = context;
    public override void InvokeAction(Action<TPayload> action, TPayload argument) => _context.Post(_ => action(argument), null);
}

/// <summary>Runs on the thread pool (Prism 8: <c>BackgroundEventSubscription</c>).</summary>
public class BackgroundEventSubscription : EventSubscription
{
    public BackgroundEventSubscription(IDelegateReference actionReference) : base(actionReference) { }
    public override void InvokeAction(Action action) => Task.Run(action);
}

/// <inheritdoc cref="BackgroundEventSubscription"/>
public class BackgroundEventSubscription<TPayload> : EventSubscription<TPayload>
{
    public BackgroundEventSubscription(IDelegateReference actionReference, IDelegateReference? filterReference) : base(actionReference, filterReference) { }
    public override void InvokeAction(Action<TPayload> action, TPayload argument) => Task.Run(() => action(argument));
}
