using System.Collections.Concurrent;
using System.Threading.Channels;

namespace AddisEats.Api.Notifications.Events;

/// <summary>
/// Raises domain events without blocking the request on notification work.
/// Producers await this call only when a subscriber's bounded buffer is full
/// (backpressure, never data loss). Producers pass
/// <see cref="CancellationToken.None"/>: the event outlives the request that
/// raised it, so a request token must never flow into the event stream.
/// </summary>
public interface IDomainEventPublisher
{
    ValueTask PublishAsync(object domainEvent, CancellationToken cancellationToken);
}

/// <summary>
/// Single-instance in-process event bus. Services raise events through
/// <see cref="IDomainEventPublisher"/>; each background consumer subscribes
/// once at startup and receives every raised event (fan-out, not competing
/// dequeue), so the notification worker and the order status broadcaster
/// observe the same stream independently.
///
/// Every subscription is a <b>bounded</b> channel (capacity 256, wait mode):
/// like the job queue, no buffer in this pipeline can grow without limit.
/// </summary>
public sealed class InMemoryDomainEventQueue : IDomainEventPublisher
{
    /// <summary>Bounded capacity per subscriber; producers wait when a consumer falls this far behind.</summary>
    public const int SubscriptionCapacity = 256;

    private readonly ConcurrentDictionary<int, Channel<object>> _subscriptions = new();
    private int _nextSubscriptionId;

    public async ValueTask PublishAsync(object domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        foreach (var subscription in _subscriptions.Values)
        {
            await subscription.Writer.WriteAsync(domainEvent, cancellationToken);
        }
    }

    /// <summary>Registers one bounded subscription; every event is delivered to every subscriber.</summary>
    public ChannelReader<object> Subscribe()
    {
        var channel = Channel.CreateBounded<object>(new BoundedChannelOptions(SubscriptionCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            AllowSynchronousContinuations = false
        });
        _subscriptions[Interlocked.Increment(ref _nextSubscriptionId)] = channel;
        return channel.Reader;
    }
}
