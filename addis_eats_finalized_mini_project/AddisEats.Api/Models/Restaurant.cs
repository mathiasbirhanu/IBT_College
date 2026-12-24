namespace AddisEats.Api.Models;

/// <summary>
/// Internal restaurant entity. Never returned directly from an endpoint; the
/// API maps it to <see cref="RestaurantDto"/> through a mapping method.
/// </summary>
public sealed record Restaurant(
    int Id,
    string Name,
    string Area,
    bool IsAcceptingOrders,
    decimal DeliveryFeeEtb);
