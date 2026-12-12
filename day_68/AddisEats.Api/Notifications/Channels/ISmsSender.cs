namespace AddisEats.Api.Notifications.Channels;

public sealed record SmsMessage(
    string ToPhoneNumber,
    string Text);

public sealed record SmsSendResult(bool Success, string? Error)
{
    public static SmsSendResult Successful() => new(true, null);

    public static SmsSendResult Failed(string error) => new(false, error);
}

/// <summary>
/// SMS transport abstraction for order-lifecycle messages. The development
/// implementation writes message files to the local notification directory;
/// a production gateway registers in its place.
/// </summary>
public interface ISmsSender
{
    Task<SmsSendResult> SendAsync(SmsMessage message, CancellationToken cancellationToken);
}
