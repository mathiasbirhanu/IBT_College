namespace AddisEats.Api.Notifications.Outbox;

public enum NotificationChannel
{
    Email,
    Sms
}

public enum NotificationCategory
{
    /// <summary>Order-lifecycle messages that are always delivered; exempt from notification preferences.</summary>
    Transactional,

    /// <summary>Marketing-style messages delivered only when the recipient opted in.</summary>
    Promotional
}

public enum OutboxStatus
{
    /// <summary>Ready for dispatch; eligible to be claimed for delivery.</summary>
    Pending,

    /// <summary>Claimed and queued as a job in the bounded job queue (in flight).</summary>
    Queued,

    Sent,
    DeadLettered
}

/// <summary>
/// One queued notification. Created by the event worker with fully rendered
/// bodies, delivered by the dispatcher. The idempotency key guarantees that a
/// retried send produces exactly one message.
/// </summary>
public sealed class OutboxMessage
{
    public required Guid Id { get; init; }

    public required string IdempotencyKey { get; init; }

    public required string EventName { get; init; }

    public required NotificationChannel Channel { get; init; }

    public required NotificationCategory Category { get; init; }

    public required Guid RecipientUserId { get; init; }

    /// <summary>Delivery address resolved at enqueue time; never logged.</summary>
    public required string RecipientAddress { get; init; }

    /// <summary>Subject lines carry order numbers only — never a name, amount, or area.</summary>
    public required string Subject { get; init; }

    public string? HtmlBody { get; init; }

    public required string TextBody { get; init; }

    public required DateTimeOffset CreatedAtUtc { get; init; }

    public int AttemptCount { get; internal set; }

    public DateTimeOffset NextAttemptAtUtc { get; internal set; }

    public DateTimeOffset? SentAtUtc { get; internal set; }

    /// <summary>Operational failure label; never contains exception details, addresses, or bodies.</summary>
    public string? LastError { get; internal set; }

    public OutboxStatus Status { get; internal set; } = OutboxStatus.Pending;
}
