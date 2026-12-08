namespace AddisEats.Api.Authorization;

public sealed record RestaurantAuthorizationResource(int RestaurantId)
    : IRestaurantOwnedResource;
