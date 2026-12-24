using AddisEats.Api.Notifications.Channels;
using AddisEats.Api.Notifications.Events;
using AddisEats.Api.Notifications.Outbox;
using AddisEats.Api.Notifications.Preferences;

namespace AddisEats.Api.Notifications.Templates;

/// <summary>
/// One ready-to-send notification produced by applying the notification
/// matrix to a raised domain event. Bodies are fully rendered here; the
/// outbox stores finished content only.
/// </summary>
public sealed record NotificationDraft(
    string EventName,
    NotificationChannel Channel,
    NotificationCategory Category,
    Guid RecipientUserId,
    string RecipientAddress,
    string Subject,
    string? HtmlBody,
    string TextBody,
    string IdempotencyKey);

/// <summary>
/// Applies the notification matrix: each raised event is resolved to
/// recipient, channel, category, subject, and rendered HTML and text bodies.
/// Transactional rows bypass preferences; promotional rows require opt-in.
/// Subject lines carry order numbers only — never a name, amount, or area.
/// </summary>
public sealed class NotificationContentBuilder
{
    private const string FallbackEmailDomain = "dev.addiseats.invalid";

    private readonly IUserNotificationDirectory _directory;
    private readonly INotificationPreferenceStore _preferences;
    private readonly NotificationTemplateRenderer _renderer;

    public NotificationContentBuilder(
        IUserNotificationDirectory directory,
        INotificationPreferenceStore preferences,
        NotificationTemplateRenderer renderer)
    {
        _directory = directory;
        _preferences = preferences;
        _renderer = renderer;
    }

    public IReadOnlyList<NotificationDraft> BuildDrafts(
        object domainEvent,
        DateTimeOffset nowUtc)
    {
        return domainEvent switch
        {
            OrderPlacedEvent placed => BuildOrderPlacedDrafts(placed),
            CourierAssignedEvent assigned => BuildCourierAssignedDrafts(assigned),
            DeliveryConfirmedEvent confirmed => BuildDeliveryConfirmedDrafts(confirmed),
            MenuItemUpdatedEvent menuUpdated => BuildMenuUpdatedDrafts(menuUpdated),
            _ => []
        };
    }

    private IReadOnlyList<NotificationDraft> BuildOrderPlacedDrafts(OrderPlacedEvent domainEvent)
    {
        var drafts = new List<NotificationDraft>();

        var customer = _directory.GetContact(domainEvent.CustomerUserId);
        if (customer is not null)
        {
            var tokens = new Dictionary<string, string>
            {
                ["OrderId"] = domainEvent.OrderId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["RestaurantName"] = domainEvent.RestaurantName,
                ["PlacedAtAddis"] = NotificationFormatting.FormatAddis(domainEvent.PlacedAtUtc),
                ["ItemCount"] = domainEvent.Items.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["OrderTotalEtb"] = NotificationFormatting.FormatEtb(domainEvent.TotalEtb)
            };
            var markup = MarkupTokens(RenderOrderItemsHtml(domainEvent.Items));
            drafts.Add(new NotificationDraft(
                "order.placed",
                NotificationChannel.Email,
                NotificationCategory.Transactional,
                customer.UserId,
                ResolveEmail(customer),
                $"Addis Eats: order #{domainEvent.OrderId} confirmed",
                _renderer.RenderHtml("OrderPlacedCustomer", tokens, markup),
                _renderer.RenderText("OrderPlacedCustomer", TextTokens(tokens, RenderOrderItemsText(domainEvent.Items))),
                $"order.placed:order:{domainEvent.OrderId}:customer:{customer.UserId}:email"));
        }

        var restaurant = _directory.GetContactByRestaurantId(domainEvent.RestaurantId);
        if (restaurant is not null)
        {
            var tokens = new Dictionary<string, string>
            {
                ["OrderId"] = domainEvent.OrderId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["PlacedAtAddis"] = NotificationFormatting.FormatAddis(domainEvent.PlacedAtUtc),
                ["ItemCount"] = domainEvent.Items.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["OrderTotalEtb"] = NotificationFormatting.FormatEtb(domainEvent.TotalEtb)
            };
            var markup = MarkupTokens(RenderOrderItemsHtml(domainEvent.Items));
            drafts.Add(new NotificationDraft(
                "order.placed",
                NotificationChannel.Email,
                NotificationCategory.Transactional,
                restaurant.UserId,
                ResolveEmail(restaurant),
                $"Addis Eats: new order #{domainEvent.OrderId} received",
                _renderer.RenderHtml("OrderPlacedRestaurant", tokens, markup),
                _renderer.RenderText("OrderPlacedRestaurant", TextTokens(tokens, RenderOrderItemsText(domainEvent.Items))),
                $"order.placed:order:{domainEvent.OrderId}:restaurant:{domainEvent.RestaurantId}:email"));
        }

        return drafts;
    }

    private static IReadOnlyDictionary<string, string> MarkupTokens(string orderItemsHtml) =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["OrderItemsHtml"] = orderItemsHtml
        };

    private static IReadOnlyDictionary<string, string> TextTokens(
        IReadOnlyDictionary<string, string> tokens,
        string orderItemsText)
    {
        var textTokens = new Dictionary<string, string>(tokens, StringComparer.Ordinal);
        textTokens["OrderItemsText"] = orderItemsText;
        return textTokens;
    }

    private IReadOnlyList<NotificationDraft> BuildCourierAssignedDrafts(CourierAssignedEvent domainEvent)
    {
        var customer = _directory.GetContact(domainEvent.CustomerUserId);
        if (customer is null)
        {
            return [];
        }

        var assignedAt = NotificationFormatting.FormatAddis(domainEvent.AssignedAtUtc);
        var smsText = $"Addis Eats: a courier is on the way for order #{domainEvent.OrderId}. " +
                      $"Assigned at {assignedAt}. Track the order in your account.";
        return
        [
            new NotificationDraft(
                "courier.assigned",
                NotificationChannel.Email,
                NotificationCategory.Transactional,
                customer.UserId,
                ResolveEmail(customer),
                $"Addis Eats: courier assigned to order #{domainEvent.OrderId}",
                _renderer.RenderHtml("CourierAssignedCustomer", EmailTokens(domainEvent.OrderId, domainEvent.RestaurantName, assignedAt)),
                _renderer.RenderText("CourierAssignedCustomer", EmailTokens(domainEvent.OrderId, domainEvent.RestaurantName, assignedAt)),
                $"courier.assigned:order:{domainEvent.OrderId}:customer:{customer.UserId}:email"),
            new NotificationDraft(
                "courier.assigned",
                NotificationChannel.Sms,
                NotificationCategory.Transactional,
                customer.UserId,
                customer.PhoneNumber,
                $"Addis Eats: courier assigned to order #{domainEvent.OrderId}",
                HtmlBody: null,
                smsText,
                $"courier.assigned:order:{domainEvent.OrderId}:customer:{customer.UserId}:sms")
        ];
    }

    private IReadOnlyList<NotificationDraft> BuildDeliveryConfirmedDrafts(DeliveryConfirmedEvent domainEvent)
    {
        var drafts = new List<NotificationDraft>();
        var stamp = domainEvent.ConfirmedAtUtc.ToString("yyyyMMddHHmmssfff", System.Globalization.CultureInfo.InvariantCulture);
        var confirmedAt = NotificationFormatting.FormatAddis(domainEvent.ConfirmedAtUtc);

        var customer = _directory.GetContact(domainEvent.CustomerUserId);
        if (customer is not null)
        {
            var smsText = $"Addis Eats: delivery for order #{domainEvent.OrderId} is confirmed at {confirmedAt}. " +
                          "Thank you for ordering.";
            drafts.Add(new NotificationDraft(
                "delivery.confirmed",
                NotificationChannel.Email,
                NotificationCategory.Transactional,
                customer.UserId,
                ResolveEmail(customer),
                $"Addis Eats: delivery confirmation received for order #{domainEvent.OrderId}",
                _renderer.RenderHtml("DeliveryConfirmedCustomer", EmailTokens(domainEvent.OrderId, domainEvent.RestaurantName, confirmedAt)),
                _renderer.RenderText("DeliveryConfirmedCustomer", EmailTokens(domainEvent.OrderId, domainEvent.RestaurantName, confirmedAt)),
                $"delivery.confirmed:order:{domainEvent.OrderId}:{stamp}:customer:{customer.UserId}:email"));
            drafts.Add(new NotificationDraft(
                "delivery.confirmed",
                NotificationChannel.Sms,
                NotificationCategory.Transactional,
                customer.UserId,
                customer.PhoneNumber,
                $"Addis Eats: delivery confirmation received for order #{domainEvent.OrderId}",
                HtmlBody: null,
                smsText,
                $"delivery.confirmed:order:{domainEvent.OrderId}:{stamp}:customer:{customer.UserId}:sms"));
        }

        var restaurant = _directory.GetContactByRestaurantId(domainEvent.RestaurantId);
        if (restaurant is not null)
        {
            drafts.Add(new NotificationDraft(
                "delivery.confirmed",
                NotificationChannel.Email,
                NotificationCategory.Transactional,
                restaurant.UserId,
                ResolveEmail(restaurant),
                $"Addis Eats: delivery confirmation received for order #{domainEvent.OrderId}",
                _renderer.RenderHtml("DeliveryConfirmedRestaurant", EmailTokens(domainEvent.OrderId, null, confirmedAt)),
                _renderer.RenderText("DeliveryConfirmedRestaurant", EmailTokens(domainEvent.OrderId, null, confirmedAt)),
                $"delivery.confirmed:order:{domainEvent.OrderId}:{stamp}:restaurant:{domainEvent.RestaurantId}:email"));
        }

        return drafts;
    }

    private IReadOnlyList<NotificationDraft> BuildMenuUpdatedDrafts(MenuItemUpdatedEvent domainEvent)
    {
        var updatedAt = NotificationFormatting.FormatAddis(domainEvent.UpdatedAtUtc);
        var stamp = domainEvent.UpdatedAtUtc.ToString("yyyyMMddHHmmssfff", System.Globalization.CultureInfo.InvariantCulture);
        var drafts = new List<NotificationDraft>();
        var customers = _directory.GetContactsByRole(Models.Identity.UserRole.Customer);
        foreach (var customer in customers)
        {
            var preference = _preferences.Get(customer.UserId);
            if (!preference.PromotionalEmailOptIn)
            {
                continue;
            }

            var tokens = new Dictionary<string, string>
            {
                ["RestaurantName"] = domainEvent.RestaurantName,
                ["ItemName"] = domainEvent.ItemName,
                ["Category"] = domainEvent.Category,
                ["Description"] = domainEvent.Description,
                ["PriceEtb"] = NotificationFormatting.FormatEtb(domainEvent.PriceEtb),
                ["UpdatedAtAddis"] = updatedAt
            };
            drafts.Add(new NotificationDraft(
                "menu.updated",
                NotificationChannel.Email,
                NotificationCategory.Promotional,
                customer.UserId,
                ResolveEmail(customer),
                "Addis Eats: menu updates available",
                _renderer.RenderHtml("MenuUpdatedCustomer", tokens),
                _renderer.RenderText("MenuUpdatedCustomer", tokens),
                $"menu.updated:item:{domainEvent.MenuItemId}:{stamp}:customer:{customer.UserId}:email"));
        }

        return drafts;
    }

    private static Dictionary<string, string> EmailTokens(int orderId, string? restaurantName, string occurredAtAddis)
    {
        var tokens = new Dictionary<string, string>
        {
            ["OrderId"] = orderId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["OccurredAtAddis"] = occurredAtAddis
        };
        if (restaurantName is not null)
        {
            tokens["RestaurantName"] = restaurantName;
        }

        return tokens;
    }

    private static string RenderOrderItemsHtml(IReadOnlyList<OrderNotificationItem> items)
    {
        var lines = items.Select(item =>
            "<li>" +
            item.Quantity.ToString(System.Globalization.CultureInfo.InvariantCulture) +
            " × " +
            NotificationTemplateRenderer.EncodeHtmlValue(item.MenuItemName) +
            " — " +
            NotificationFormatting.FormatEtb(item.LineTotalEtb) +
            "</li>");
        return string.Join(string.Empty, lines);
    }

    private static string RenderOrderItemsText(IReadOnlyList<OrderNotificationItem> items) =>
        string.Join(
            "\r\n",
            items.Select(item =>
                $"{item.Quantity} × {item.MenuItemName} — {NotificationFormatting.FormatEtb(item.LineTotalEtb)}"));

    private static string ResolveEmail(NotificationContact contact) =>
        contact.Email ?? $"{contact.UserId:N}@{FallbackEmailDomain}";
}
