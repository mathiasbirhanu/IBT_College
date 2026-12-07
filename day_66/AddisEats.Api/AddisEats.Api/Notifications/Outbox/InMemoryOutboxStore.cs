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

    void MarkSent(OutboxMessage message, DateTimeOffset sentAtUtc);

    void MarkRetry(OutboxMessage message, DateTimeOffset nextAttemptAtUtc, string error);

    void MarkDeadLettered(OutboxMessage message, DateTimeOffset atUtc, string error);
}

public sealed class InMemoryOutboxStore : IOutboxStore
{
    private readonly ConcurrentDictionary<Guid, OutboxMessage> _messages = new();
    private readonly HashSet<string> _idempotencyKeys = new(StringComparer.Ordinal);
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

    public void MarkSent(OutboxMessage message, DateTimeOffset sentAtUtc)
    {
        message.Status = OutboxStatus.Sent;
        message.SentAtUtc = sentAtUtc;
    }

    public void MarkRetry(OutboxMessage message, DateTimeOffset nextAttemptAtUtc, string error)
    {
        message.NextAttemptAtUtc = nextAttemptAtUtc;
        message.LastError = error;
    }

    public void MarkDeadLettered(OutboxMessage message, DateTimeOffset atUtc, string error)
    {
        message.Status = OutboxStatus.DeadLettered;
        message.LastError = error;
        message.NextAttemptAtUtc = atUtc;
    }
}
