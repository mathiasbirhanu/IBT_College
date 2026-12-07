using System.Collections.Concurrent;

namespace AddisEats.Api.Notifications.Events;

/// <summary>Raises domain events without blocking the request on notification work.</summary>
public interface IDomainEventPublisher
{
    void Publish(object domainEvent);
}

/// <summary>One consumer's view of the event stream; every subscriber receives every event.</summary>
public interface IDomainEventSubscription
{
    bool TryDequeue(out object? domainEvent);
}

/// <summary>
/// Single-instance in-process event bus. Services raise events through
/// <see cref="IDomainEventPublisher"/>; each background consumer subscribes
/// once at startup and receives every raised event (fan-out, not competing
/// dequeue), so the notification worker and the order status broadcaster
/// observe the same stream independently.
/// </summary>
public sealed class InMemoryDomainEventQueue : IDomainEventPublisher
{
    private readonly ConcurrentDictionary<int, ConcurrentQueue<object>> _subscriptions = new();
    private int _nextSubscriptionId;

    public void Publish(object domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        foreach (var subscription in _subscriptions.Values)
        {
            subscription.Enqueue(domainEvent);
        }
    }

    public IDomainEventSubscription Subscribe()
    {
        var subscription = new Subscription();
        _subscriptions[Interlocked.Increment(ref _nextSubscriptionId)] = subscription.Queue;
        return subscription;
    }

    private sealed class Subscription : IDomainEventSubscription
    {
        internal ConcurrentQueue<object> Queue { get; } = new();

        public bool TryDequeue(out object? domainEvent) =>
            Queue.TryDequeue(out domainEvent);
    }
}
