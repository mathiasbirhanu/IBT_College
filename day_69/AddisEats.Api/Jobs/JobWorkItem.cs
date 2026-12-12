using AddisEats.Api.Notifications.Outbox;

namespace AddisEats.Api.Jobs;

/// <summary>
/// The kinds of deferred work the job system carries. Adding a job type means
/// adding an enum member, a payload field where needed, a case in the
/// consuming worker, and a row in the README job map.
/// </summary>
public enum BackgroundJobKind
{
    /// <summary>Deliver one fully rendered outbox notification through its channel (email or SMS).</summary>
    SendOutboxNotification,

    /// <summary>Reserved for future deferred work; never enqueued today.</summary>
    Unused = 0xFFFF
}

/// <summary>
/// One unit of deferred work flowing through the bounded job queue.
///
/// The item never carries a request <see cref="CancellationToken"/>: the
/// request that produced the work is long gone by the time the job runs, so
/// the consuming worker passes its own stopping token to every call. The
/// payload is immutable data resolved at enqueue time (recipient, rendered
/// bodies, bookkeeping) — never live scoped services.
/// </summary>
public sealed record JobWorkItem(
    BackgroundJobKind Kind,
    string JobName,
    OutboxMessage Message,
    DateTimeOffset EnqueuedAtUtc)
{
    public static JobWorkItem ForOutboxNotification(OutboxMessage message) => new(
        BackgroundJobKind.SendOutboxNotification,
        $"send:{message.EventName}:{message.Channel}",
        message,
        DateTimeOffset.UtcNow);
}
