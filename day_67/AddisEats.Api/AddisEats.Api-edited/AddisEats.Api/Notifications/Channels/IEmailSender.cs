namespace AddisEats.Api.Notifications.Channels;

/// <summary>A fully composed email message ready for a transport. Addresses and bodies are never logged.</summary>
public sealed record EmailMessage(
    string FromAddress,
    string FromName,
    string ToAddress,
    string Subject,
    string? HtmlBody,
    string TextBody);

public sealed record EmailSendResult(bool Success, string? Error)
{
    public static EmailSendResult Successful() => new(true, null);

    public static EmailSendResult Failed(string error) => new(false, error);
}

/// <summary>
/// Email transport abstraction. The development implementation writes RFC 822
/// .eml files to the local notification directory; production registers an
/// SMTP provider whose credentials come from User Secrets.
/// </summary>
public interface IEmailSender
{
    Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken);
}
