namespace AddisEats.Api.Authorization;

public sealed record OrderAuthorizationResource(
    Guid CustomerUserId,
    int RestaurantId,
    Guid? CourierUserId) : IRestaurantOwnedResource;
