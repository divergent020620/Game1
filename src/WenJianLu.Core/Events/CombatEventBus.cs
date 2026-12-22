namespace WenJianLu.Core.Events;

/// <summary>
/// Synchronous, deterministic publish/subscribe bus for <see cref="CombatEvent"/>.
/// Handlers run in registration order on the publishing thread. Publishing iterates
/// a snapshot of the subscriber list, so subscribing or disposing inside a handler
/// is safe; a subscription disposed mid-publish is skipped for the rest of that publish.
/// </summary>
public sealed class CombatEventBus
{
    private readonly object _gate = new();
    private readonly List<Subscription> _subscriptions = new();

    /// <summary>Subscribes to every <see cref="CombatEvent"/>.</summary>
    public IDisposable Subscribe(Action<CombatEvent> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return Add(eventType: null, handler);
    }

    /// <summary>Subscribes to events assignable to <typeparamref name="TEvent"/> only.</summary>
    public IDisposable Subscribe<TEvent>(Action<TEvent> handler)
        where TEvent : CombatEvent
    {
        ArgumentNullException.ThrowIfNull(handler);
        return Add(typeof(TEvent), combatEvent => handler((TEvent)combatEvent));
    }

    /// <summary>Delivers <paramref name="combatEvent"/> to all active matching subscribers in registration order.</summary>
    public void Publish(CombatEvent combatEvent)
    {
        ArgumentNullException.ThrowIfNull(combatEvent);

        Subscription[] snapshot;
        lock (_gate)
        {
            snapshot = _subscriptions.ToArray();
        }

        foreach (Subscription subscription in snapshot)
        {
            if (subscription.IsActive)
            {
                subscription.Dispatch(combatEvent);
            }
        }
    }

    /// <summary>Removes every subscription. Existing subscription handles remain safe to dispose.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            foreach (Subscription subscription in _subscriptions)
            {
                subscription.Deactivate();
            }

            _subscriptions.Clear();
        }
    }

    private Subscription Add(Type? eventType, Action<CombatEvent> handler)
    {
        var subscription = new Subscription(this, eventType, handler);
        lock (_gate)
        {
            _subscriptions.Add(subscription);
        }

        return subscription;
    }

    private void Remove(Subscription subscription)
    {
        lock (_gate)
        {
            _subscriptions.Remove(subscription);
        }
    }

    private sealed class Subscription : IDisposable
    {
        private readonly CombatEventBus _bus;
        private readonly Type? _eventType;
        private readonly Action<CombatEvent> _handler;

        public Subscription(CombatEventBus bus, Type? eventType, Action<CombatEvent> handler)
        {
            _bus = bus;
            _eventType = eventType;
            _handler = handler;
            IsActive = true;
        }

        public bool IsActive { get; private set; }

        public void Dispatch(CombatEvent combatEvent)
        {
            if (_eventType is null || _eventType.IsInstanceOfType(combatEvent))
            {
                _handler(combatEvent);
            }
        }

        public void Deactivate()
        {
            IsActive = false;
        }

        public void Dispose()
        {
            if (!IsActive)
            {
                return;
            }

            IsActive = false;
            _bus.Remove(this);
        }
    }
}

/// <summary>
/// Single-combat event sequence source: yields 1, 2, 3, ... monotonically.
/// </summary>
public sealed class EventSequenceGenerator
{
    private long _lastIssued;

    public long Current => Interlocked.Read(ref _lastIssued);

    /// <summary>Reserves and returns the next sequence number (first call returns 1).</summary>
    public long Next()
    {
        return Interlocked.Increment(ref _lastIssued);
    }
}
