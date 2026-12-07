using System.Collections.Concurrent;

namespace AddisEats.Api.Notifications.Events;

/// <summary>Raises domain events without blocking the request on notification work.</summary>
public interface IDomainEventPublisher
{
    void Publish(object domainEvent);
}

/// <summary>Consumes domain events raised by services; handled outside the requesting call path.</summary>
public interface IDomainEventConsumer
{
    bool TryDequeue(out object? domainEvent);
}

/// <summary>
/// Single-instance in-process event queue. Services raise events through
/// <see cref="IDomainEventPublisher"/>; the background event worker consumes
/// them through <see cref="IDomainEventConsumer"/>.
/// </summary>
public sealed class InMemoryDomainEventQueue : IDomainEventPublisher, IDomainEventConsumer
{
    private readonly ConcurrentQueue<object> _queue = new();

    public void Publish(object domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        _queue.Enqueue(domainEvent);
    }

    public bool TryDequeue(out object? domainEvent) =>
        _queue.TryDequeue(out domainEvent);
}
