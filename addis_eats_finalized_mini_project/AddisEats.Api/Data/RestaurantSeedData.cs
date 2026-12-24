using AddisEats.Api.Models;

namespace AddisEats.Api.Data;

/// <summary>
/// Seed catalogue: twelve restaurants across four Addis Ababa areas, kept in
/// one place so additional days of features can build on the same shape.
/// </summary>
internal static class RestaurantSeedData
{
    public static readonly IReadOnlyList<Restaurant> All =
    [
        new Restaurant(1, "Bole Injera House", "Bole", IsAcceptingOrders: true, DeliveryFeeEtb: 40m),
        new Restaurant(2, "Piassa Habesha Kitchen", "Piassa", IsAcceptingOrders: false, DeliveryFeeEtb: 75m),
        new Restaurant(3, "Kazanchis Kitfo Corner", "Kazanchis", IsAcceptingOrders: true, DeliveryFeeEtb: 55m),
        new Restaurant(4, "Megenagna Mesob", "Megenagna", IsAcceptingOrders: true, DeliveryFeeEtb: 60m),
        new Restaurant(5, "Bole Raw Meat House", "Bole", IsAcceptingOrders: true, DeliveryFeeEtb: 65m),
        new Restaurant(6, "Piassa Pasta and Tibs", "Piassa", IsAcceptingOrders: true, DeliveryFeeEtb: 50m),
        new Restaurant(7, "Kazanchis Coffee and Injera", "Kazanchis", IsAcceptingOrders: true, DeliveryFeeEtb: 30m),
        new Restaurant(8, "Megenagna Grill", "Megenagna", IsAcceptingOrders: false, DeliveryFeeEtb: 80m),
        new Restaurant(9, "Bole Breakfast Club", "Bole", IsAcceptingOrders: true, DeliveryFeeEtb: 35m),
        new Restaurant(10, "Piassa Vegan Table", "Piassa", IsAcceptingOrders: true, DeliveryFeeEtb: 45m),
        new Restaurant(11, "Kazanchis Family Restaurant", "Kazanchis", IsAcceptingOrders: true, DeliveryFeeEtb: 70m),
        new Restaurant(12, "Megenagna Fast Bites", "Megenagna", IsAcceptingOrders: true, DeliveryFeeEtb: 25m)
    ];
}
