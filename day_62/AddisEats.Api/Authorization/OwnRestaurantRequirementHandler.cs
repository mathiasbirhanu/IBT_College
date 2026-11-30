using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;

namespace AddisEats.Api.Authorization;

public sealed class OwnRestaurantRequirementHandler
    : AuthorizationHandler<OwnRestaurantRequirement, IRestaurantOwnedResource>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        OwnRestaurantRequirement requirement,
        IRestaurantOwnedResource resource)
    {
        var restaurantId = context.User.FindFirstValue("restaurant_id");
        if (context.User.IsInRole("Restaurant") &&
            int.TryParse(restaurantId, out var assignedRestaurantId) &&
            assignedRestaurantId == resource.RestaurantId)
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
