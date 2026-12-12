using AddisEats.Api.Notifications.Outbox;
using Microsoft.Extensions.Options;

namespace AddisEats.Api.Notifications.Channels;

/// <summary>Email delivery channel backed by the configured <see cref="IEmailSender"/> transport.</summary>
public sealed class EmailNotificationChannel : INotificationChannel
{
    private readonly IEmailSender _emailSender;
    private readonly EmailNotificationOptions _emailOptions;

    public EmailNotificationChannel(
        IEmailSender emailSender,
        IOptions<NotificationOptions> options)
    {
        _emailSender = emailSender;
        _emailOptions = options.Value.Email;
    }

    public string Name => "Email";

    public async Task<NotificationSendOutcome> SendAsync(
        OutboxMessage message,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = await _emailSender.SendAsync(
            new EmailMessage(
                _emailOptions.FromAddress,
                _emailOptions.FromName,
                message.RecipientAddress,
                message.Subject,
                message.HtmlBody,
                message.TextBody),
            cancellationToken);
        return result.Success
            ? NotificationSendOutcome.Successful()
            : NotificationSendOutcome.Failed(result.Error ?? "email send failed");
    }
}
