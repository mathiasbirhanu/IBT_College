namespace AddisEats.Api.Models;

internal sealed record Order(
    int Id,
    int RestaurantId,
    string RestaurantName,
    string CustomerPhone,
    string? DeliveryNotes,
    IReadOnlyList<OrderItem> Items,
    decimal TotalEtb,
    DateTimeOffset CreatedAt);

internal sealed record OrderItem(
    int MenuItemId,
    string MenuItemName,
    int Quantity,
    decimal UnitPriceEtb,
    decimal LineTotalEtb);
