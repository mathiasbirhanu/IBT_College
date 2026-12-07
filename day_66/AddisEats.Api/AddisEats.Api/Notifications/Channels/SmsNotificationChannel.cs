using AddisEats.Api.Notifications.Outbox;

namespace AddisEats.Api.Notifications.Channels;

/// <summary>
/// SMS delivery channel for short order-lifecycle messages. SMS carries the
/// same subject-line discipline as email: order numbers only, no names,
/// amounts, or areas.
/// </summary>
public sealed class SmsNotificationChannel : INotificationChannel
{
    private const int MaxSmsBodyLength = 480;

    private readonly ISmsSender _smsSender;

    public SmsNotificationChannel(ISmsSender smsSender)
    {
        _smsSender = smsSender;
    }

    public string Name => "Sms";

    public async Task<NotificationSendOutcome> SendAsync(
        OutboxMessage message,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var text = Truncate(message.TextBody);
        var result = await _smsSender.SendAsync(
            new SmsMessage(message.RecipientAddress, text),
            cancellationToken);
        return result.Success
            ? NotificationSendOutcome.Successful()
            : NotificationSendOutcome.Failed(result.Error ?? "sms send failed");
    }

    private static string Truncate(string text) =>
        text.Length <= MaxSmsBodyLength ? text : text[..MaxSmsBodyLength];
}
