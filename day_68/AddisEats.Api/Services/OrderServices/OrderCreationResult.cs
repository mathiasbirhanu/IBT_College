using AddisEats.Api.Models;

namespace AddisEats.Api.Services.OrderServices;

public enum OrderCreationFailure
{
    InvalidItems,
    RestaurantNotFound,
    RestaurantNotAcceptingOrders,
    MenuItemNotFound,
    OrderIdConflict
}

public sealed record OrderCreationResult(
    OrderResponse? Response,
    OrderCreationFailure? Failure)
{
    public static OrderCreationResult Created(OrderResponse response) =>
        new(response, null);

    public static OrderCreationResult Rejected(OrderCreationFailure failure) =>
        new(null, failure);
}
