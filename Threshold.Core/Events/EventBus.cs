using Threshold.Core.Abstractions;
namespace Threshold.Core.Events;

public class EventBus : IEventBus
{
    private sealed record Subscription(WeakReference<object> Listener, Action<object?, object?> Callback)
    {
        // Cleared under _gate when the subscription is removed, so a dispatch that already took a snapshot skips it.
        public volatile bool Active = true;
    }

    private readonly Lock _gate = new();

    private readonly Dictionary<string, List<Subscription>> _events = new(StringComparer.Ordinal);

    public void AddListener(string eventName, object listener, Action<object?, object?> callback)
    {
        AddListenerCore(eventName, listener, priority: null, callback);
    }

    public void AddListener(string eventName, object listener, int priority, Action<object?, object?> callback)
    {
        AddListenerCore(eventName, listener, priority, callback);
    }

    private void AddListenerCore(string eventName, object listener, int? priority, Action<object?, object?> callback)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventName);
        ArgumentNullException.ThrowIfNull(listener);
        ArgumentNullException.ThrowIfNull(callback);

        lock (_gate)
        {
            if (!_events.TryGetValue(eventName, out var subscriptions))
            {
                subscriptions = [];
                _events.Add(eventName, subscriptions);
            }

            subscriptions.RemoveAll(s => !s.Listener.TryGetTarget(out _));

            if (subscriptions.Any(s => s.Listener.TryGetTarget(out var target) && ReferenceEquals(target, listener)))
            {
                return;
            }

            var subscription = new Subscription(new WeakReference<object>(listener), callback);

            var index = priority is null ? subscriptions.Count : Math.Clamp(priority.Value - 1, 0, subscriptions.Count);

            subscriptions.Insert(index, subscription);
        }
    }

    public void RemoveListener(object listener)
    {
        ArgumentNullException.ThrowIfNull(listener);

        lock (_gate)
        {
            foreach (var eventName in _events.Keys.ToArray())
            {
                RemoveFromEvent(eventName, listener);
            }
        }
    }

    public void RemoveListener(string eventName, object listener)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventName);
        ArgumentNullException.ThrowIfNull(listener);

        lock (_gate)
        {
            RemoveFromEvent(eventName, listener);
        }
    }

    private void RemoveFromEvent(string eventName, object listener)
    {
        if (!_events.TryGetValue(eventName, out var subscriptions))
        {
            return;
        }

        subscriptions.RemoveAll(s =>
        {
            var remove = !s.Listener.TryGetTarget(out var target) || ReferenceEquals(target, listener);

            if (remove)
            {
                s.Active = false;
            }

            return remove;
        });

        if (subscriptions.Count == 0)
        {
            _events.Remove(eventName);
        }
    }

    public void SendEvent(string eventName, object? sender = null, object? message = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventName);

        Subscription[] snapshot;

        lock (_gate)
        {
            if (!_events.TryGetValue(eventName, out var subscriptions))
            {
                return;
            }

            subscriptions.RemoveAll(s => !s.Listener.TryGetTarget(out _));

            if (subscriptions.Count == 0)
            {
                _events.Remove(eventName);
                return;
            }

            snapshot = [.. subscriptions];
        }

        List<Exception>? errors = null;

        foreach (var subscription in snapshot)
        {
            if (!subscription.Active || !subscription.Listener.TryGetTarget(out _))
            {
                continue;
            }

            try
            {
                subscription.Callback(sender, message);
            }
            catch (Exception ex)
            {
                // One failing listener must not stop delivery to the others.
                errors ??= [];
                errors.Add(ex);
            }
        }

        if (errors is not null)
        {
            throw new AggregateException("One or more EventBus listeners threw during dispatch.", errors);
        }
    }
}
