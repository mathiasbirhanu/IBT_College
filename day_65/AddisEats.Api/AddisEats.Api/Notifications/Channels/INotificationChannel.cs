using AddisEats.Api.Notifications.Outbox;

namespace AddisEats.Api.Notifications.Channels;

public sealed record NotificationSendOutcome(bool Success, string? Error)
{
    public static NotificationSendOutcome Successful() => new(true, null);

    public static NotificationSendOutcome Failed(string error) => new(false, error);
}

/// <summary>
/// A delivery channel (email, SMS) able to send one outbox message. Channel
/// implementations own transport details; the dispatcher only sees outcomes.
/// </summary>
public interface INotificationChannel
{
    /// <summary>Channel name matching <see cref="Outbox.NotificationChannel"/> values ("Email", "Sms").</summary>
    string Name { get; }

    Task<NotificationSendOutcome> SendAsync(OutboxMessage message, CancellationToken cancellationToken);
}
