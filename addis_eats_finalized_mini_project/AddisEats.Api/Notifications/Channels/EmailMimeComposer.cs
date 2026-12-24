using System.Globalization;
using System.Text;

namespace AddisEats.Api.Notifications.Channels;

/// <summary>
/// Composes RFC 822 .eml content. Shared by the development file sender and by
/// the committed sample files under docs/, so the samples are exactly what the
/// development sender produces.
/// </summary>
public static class EmailMimeComposer
{
    public static string Compose(
        EmailMessage message,
        DateTimeOffset sentAtUtc,
        Guid messageId)
    {
        var boundary = $"=_addiseats_{messageId:N}";
        var builder = new StringBuilder();
        builder.Append("From: ").Append(GetFromLine(message)).Append("\r\n");
        builder.Append("To: ").Append(message.ToAddress).Append("\r\n");
        builder.Append("Subject: ").Append(message.Subject).Append("\r\n");
        builder.Append("Date: ").Append(FormatRfc5322Date(sentAtUtc)).Append("\r\n");
        builder.Append("Message-ID: <")
            .Append(messageId.ToString("N"))
            .Append("@addiseats.example>\r\n");
        builder.Append("MIME-Version: 1.0\r\n");

        if (message.HtmlBody is null)
        {
            AppendPart(builder, boundary, "text/plain", message.TextBody, closing: true);
            return builder.ToString();
        }

        builder.Append("Content-Type: multipart/alternative; boundary=\"")
            .Append(boundary)
            .Append("\"\r\n\r\n");
        AppendPart(builder, boundary, "text/plain", message.TextBody, closing: false);
        AppendPart(builder, boundary, "text/html", message.HtmlBody, closing: true);
        return builder.ToString();
    }

    private static void AppendPart(
        StringBuilder builder,
        string boundary,
        string contentType,
        string body,
        bool closing)
    {
        builder.Append("--").Append(boundary).Append("\r\n");
        builder.Append("Content-Type: ").Append(contentType).Append("; charset=utf-8\r\n");
        builder.Append("Content-Transfer-Encoding: 8bit\r\n\r\n");
        builder.Append(body.NormalizeNewlines());
        builder.Append("\r\n");
        if (closing)
        {
            builder.Append("--").Append(boundary).Append("--\r\n");
        }
    }

    private static string GetFromLine(EmailMessage message) =>
        string.IsNullOrWhiteSpace(message.FromName)
            ? message.FromAddress
            : $"{message.FromName} <{message.FromAddress}>";

    private static string FormatRfc5322Date(DateTimeOffset sentAtUtc)
    {
        var offset = sentAtUtc.Offset;
        var sign = offset >= TimeSpan.Zero ? "+" : "-";
        var offsetText = $"{sign}{Math.Abs(offset.Hours):00}{Math.Abs(offset.Minutes):00}";
        var local = sentAtUtc.ToOffset(offset);
        return $"{local.ToString("ddd, dd MMM yyyy HH:mm:ss", CultureInfo.InvariantCulture)} {offsetText}";
    }

    private static string NormalizeNewlines(this string value) =>
        value.Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "\r\n");
}
