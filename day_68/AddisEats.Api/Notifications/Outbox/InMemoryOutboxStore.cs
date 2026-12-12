using System.Collections.Concurrent;

namespace AddisEats.Api.Notifications.Outbox;

/// <summary>
/// Transactional outbox. The event worker writes fully rendered notifications;
/// the dispatcher drains them independently, so no request ever waits for a
/// provider call.
/// </summary>
public interface IOutboxStore
{
    /// <summary>Enqueues a message; returns false when the idempotency key already exists, in which case nothing is stored.</summary>
    bool TryEnqueue(OutboxMessage message);

    bool Contains(string idempotencyKey);

    IReadOnlyList<OutboxMessage> GetDue(DateTimeOffset nowUtc, int maxCount);

    /// <summary>
    /// Claims a Pending message for delivery by flipping it to Queued, so
    /// exactly one send job can exist per message. Returns false when another
    /// publisher already claimed (or finished) the message.
    /// </summary>
    bool TryClaim(OutboxMessage message);

    void MarkSent(OutboxMessage message, DateTimeOffset sentAtUtc);

    void MarkRetry(OutboxMessage message, DateTimeOffset nextAttemptAtUtc, string error);

    void MarkDeadLettered(OutboxMessage message, DateTimeOffset atUtc, string error);
}

public sealed class InMemoryOutboxStore : IOutboxStore
{
    private readonly ConcurrentDictionary<Guid, OutboxMessage> _messages = new();
    private readonly HashSet<string> _idempotencyKeys = new(StringComparer.Ordinal);
    private readonly HashSet<Guid> _claimedIds = new();
    private readonly object _idempotencyLock = new();

    public bool TryEnqueue(OutboxMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        lock (_idempotencyLock)
        {
            if (!_idempotencyKeys.Add(message.IdempotencyKey))
            {
                return false;
            }
        }

        return _messages.TryAdd(message.Id, message);
    }

    public bool Contains(string idempotencyKey)
    {
        lock (_idempotencyLock)
        {
            return _idempotencyKeys.Contains(idempotencyKey);
        }
    }

    public IReadOnlyList<OutboxMessage> GetDue(DateTimeOffset nowUtc, int maxCount) =>
        _messages.Values
            .Where(message =>
                message.Status == OutboxStatus.Pending &&
                message.NextAttemptAtUtc <= nowUtc)
            .OrderBy(message => message.NextAttemptAtUtc)
            .ThenBy(message => message.CreatedAtUtc)
            .Take(Math.Max(1, maxCount))
            .ToArray();

    public bool TryClaim(OutboxMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        lock (_idempotencyLock)
        {
            if (message.Status != OutboxStatus.Pending || !_claimedIds.Add(message.Id))
            {
                return false;
            }

            message.Status = OutboxStatus.Queued;
            return true;
        }
    }

    public void MarkSent(OutboxMessage message, DateTimeOffset sentAtUtc)
    {
        lock (_idempotencyLock)
        {
            message.Status = OutboxStatus.Sent;
            message.SentAtUtc = sentAtUtc;
            _claimedIds.Remove(message.Id);
        }
    }

    public void MarkRetry(OutboxMessage message, DateTimeOffset nextAttemptAtUtc, string error)
    {
        lock (_idempotencyLock)
        {
            message.Status = OutboxStatus.Pending;
            message.NextAttemptAtUtc = nextAttemptAtUtc;
            message.LastError = error;
            _claimedIds.Remove(message.Id);
        }
    }

    public void MarkDeadLettered(OutboxMessage message, DateTimeOffset atUtc, string error)
    {
        lock (_idempotencyLock)
        {
            message.Status = OutboxStatus.DeadLettered;
            message.LastError = error;
            message.NextAttemptAtUtc = atUtc;
            _claimedIds.Remove(message.Id);
        }
    }
}
