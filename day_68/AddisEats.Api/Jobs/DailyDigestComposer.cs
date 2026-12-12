using System.Globalization;
using AddisEats.Api.Notifications.Outbox;
using AddisEats.Api.Notifications.Templates;
using AddisEats.Api.Services.OrderServices;

namespace AddisEats.Api.Jobs;

/// <summary>Aggregated digest data for one restaurant over one window.</summary>
public sealed record DailyDigestData(
    int RestaurantId,
    string RestaurantName,
    DateTimeOffset WindowStartUtc,
    DateTimeOffset WindowEndUtc,
    IReadOnlyList<OrderDigestEntry> Orders);

/// <summary>
/// Renders the daily digest email into a fully composed outbox message. Like
/// every notification, content is finished before it enters the pipeline:
/// subject lines carry no amounts or account names, and every substituted
/// value is HTML-encoded by the template renderer.
/// </summary>
public sealed class DailyDigestComposer
{
    private readonly NotificationTemplateRenderer _renderer;

    public DailyDigestComposer(NotificationTemplateRenderer renderer)
    {
        _renderer = renderer;
    }

    /// <summary>
    /// Composes the digest message, or returns null when the recipient is
    /// unusable. The idempotency key is deterministic per Addis-Ababa day and
    /// restaurant, so a retry of the same day never duplicates the email.
    /// </summary>
    public OutboxMessage? Compose(
        DailyDigestData data,
        Guid recipientUserId,
        string recipientAddress,
        DateTimeOffset nowUtc)
    {
        if (string.IsNullOrWhiteSpace(recipientAddress) || data.Orders.Count == 0)
        {
            return null;
        }

        var digestDateAddis = TimeZoneInfo.ConvertTime(data.WindowEndUtc, AddisClock.Zone)
            .ToString("dd MMM yyyy", CultureInfo.InvariantCulture);
        var windowStartAddis = NotificationFormatting.FormatAddis(data.WindowStartUtc);
        var windowEndAddis = NotificationFormatting.FormatAddis(data.WindowEndUtc);
        var revenueEtb = data.Orders.Sum(order => order.TotalEtb);

        var tokens = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["DigestDateAddis"] = digestDateAddis,
            ["RestaurantName"] = data.RestaurantName,
            ["WindowStartAddis"] = windowStartAddis,
            ["WindowEndAddis"] = windowEndAddis,
            ["OrderCount"] = data.Orders.Count.ToString(CultureInfo.InvariantCulture),
            ["RevenueEtb"] = NotificationFormatting.FormatEtb(revenueEtb)
        };

        var idempotencyKey =
            $"daily.digest:{nowUtc.ToOffset(AddisClock.Zone.BaseUtcOffset):yyyyMMdd}:restaurant:{data.RestaurantId}:email";

        return new OutboxMessage
        {
            Id = Guid.NewGuid(),
            IdempotencyKey = idempotencyKey,
            EventName = "daily.digest",
            Channel = NotificationChannel.Email,
            Category = NotificationCategory.Transactional,
            RecipientUserId = recipientUserId,
            RecipientAddress = recipientAddress,
            Subject = "Addis Eats: daily order digest",
            HtmlBody = _renderer.RenderHtml("DailyDigestRestaurant", tokens, new Dictionary<string, string>
            {
                ["OrdersHtml"] = RenderOrdersHtml(data.Orders)
            }),
            TextBody = _renderer.RenderText("DailyDigestRestaurant", TextTokens(tokens, RenderOrdersText(data.Orders))),
            CreatedAtUtc = nowUtc,
            AttemptCount = 0,
            NextAttemptAtUtc = nowUtc
        };
    }

    private static string RenderOrdersHtml(IReadOnlyList<OrderDigestEntry> orders)
    {
        var lines = orders.Select(order =>
            "<li>" +
            "Order #" +
            order.OrderId.ToString(CultureInfo.InvariantCulture) +
            " — " +
            NotificationFormatting.FormatAddis(order.CreatedAtUtc) +
            " — " +
            NotificationFormatting.FormatEtb(order.TotalEtb) +
            "</li>");
        return string.Join(string.Empty, lines);
    }

    private static string RenderOrdersText(IReadOnlyList<OrderDigestEntry> orders) =>
        string.Join(
            "\r\n",
            orders.Select(order =>
                $"Order #{order.OrderId} — {NotificationFormatting.FormatAddis(order.CreatedAtUtc)} — {NotificationFormatting.FormatEtb(order.TotalEtb)}"));

    private static IReadOnlyDictionary<string, string> TextTokens(
        IReadOnlyDictionary<string, string> tokens,
        string ordersText)
    {
        var textTokens = new Dictionary<string, string>(tokens, StringComparer.Ordinal);
        textTokens["OrdersText"] = ordersText;
        return textTokens;
    }
}
