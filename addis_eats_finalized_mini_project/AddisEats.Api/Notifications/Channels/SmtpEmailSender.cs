using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Options;

namespace AddisEats.Api.Notifications.Channels;

/// <summary>
/// Production email transport. SMTP credentials come exclusively from User
/// Secrets or a protected environment-backed configuration provider; when the
/// host is not configured the sender reports a failure instead of attempting
/// an unconfigured connection.
/// </summary>
public sealed class SmtpEmailSender : IEmailSender
{
    private readonly SmtpNotificationOptions _smtpOptions;

    public SmtpEmailSender(IOptions<NotificationOptions> options)
    {
        _smtpOptions = options.Value.Email.Smtp;
    }

    public async Task<EmailSendResult> SendAsync(
        EmailMessage message,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(_smtpOptions.Host))
        {
            return EmailSendResult.Failed("smtp not configured");
        }

        try
        {
            using var client = new SmtpClient(_smtpOptions.Host, _smtpOptions.Port)
            {
                EnableSsl = true,
                Credentials = new NetworkCredential(_smtpOptions.Username, _smtpOptions.Password)
            };
            using var mail = new MailMessage
            {
                From = new MailAddress(message.FromAddress, message.FromName),
                Subject = message.Subject,
                Body = message.HtmlBody is null ? message.TextBody : message.HtmlBody,
                IsBodyHtml = message.HtmlBody is not null
            };
            mail.To.Add(new MailAddress(message.ToAddress));
            if (message.HtmlBody is not null)
            {
                mail.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(
                    message.TextBody,
                    System.Text.Encoding.UTF8,
                    "text/plain"));
            }

            await client.SendMailAsync(mail, cancellationToken);
            return EmailSendResult.Successful();
        }
        catch (Exception exception) when (
            exception is SmtpException or InvalidOperationException or FormatException)
        {
            return EmailSendResult.Failed($"smtp send failed ({exception.GetType().Name})");
        }
    }
}
