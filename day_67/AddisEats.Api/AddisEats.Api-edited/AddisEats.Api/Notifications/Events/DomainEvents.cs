namespace AddisEats.Api.Notifications.Events;

/// <summary>Raised by OrderService after an order is stored. Carries order data only; never contact fields.</summary>
public sealed record OrderPlacedEvent(
    int OrderId,
    Guid CustomerUserId,
    int RestaurantId,
    string RestaurantName,
    IReadOnlyList<OrderNotificationItem> Items,
    decimal TotalEtb,
    DateTimeOffset PlacedAtUtc);

/// <summary>Raised by OrderService after a courier is assigned to an order.</summary>
public sealed record CourierAssignedEvent(
    int OrderId,
    Guid CustomerUserId,
    Guid CourierUserId,
    int RestaurantId,
    string RestaurantName,
    DateTimeOffset AssignedAtUtc);

/// <summary>Raised by OrderService after a delivery confirmation upload is stored.</summary>
public sealed record DeliveryConfirmedEvent(
    int OrderId,
    Guid CustomerUserId,
    Guid CourierUserId,
    int RestaurantId,
    string RestaurantName,
    DateTimeOffset ConfirmedAtUtc);

/// <summary>Raised by MenuItemService after a menu item is updated. Promotional: delivered only to opted-in customers.</summary>
public sealed record MenuItemUpdatedEvent(
    int MenuItemId,
    int RestaurantId,
    string RestaurantName,
    string ItemName,
    string Category,
    string Description,
    decimal PriceEtb,
    DateTimeOffset UpdatedAtUtc);

public sealed record OrderNotificationItem(
    string MenuItemName,
    int Quantity,
    decimal LineTotalEtb);
