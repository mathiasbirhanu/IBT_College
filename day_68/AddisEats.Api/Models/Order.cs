namespace AddisEats.Api.Models;

internal sealed record Order(
    int Id,
    Guid CustomerUserId,
    Guid? CourierUserId,
    int RestaurantId,
    string RestaurantName,
    string CustomerPhone,
    string? DeliveryNotes,
    IReadOnlyList<OrderItem> Items,
    decimal TotalEtb,
    DateTimeOffset CreatedAt,
    string? ConfirmationStoredFileName = null,
    string? ConfirmationOriginalFileName = null);

internal sealed record OrderItem(
    int MenuItemId,
    string MenuItemName,
    int Quantity,
    decimal UnitPriceEtb,
    decimal LineTotalEtb);
