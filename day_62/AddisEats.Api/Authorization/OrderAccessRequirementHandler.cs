using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;

namespace AddisEats.Api.Authorization;

public sealed class OrderAccessRequirementHandler
    : AuthorizationHandler<OrderAccessRequirement, OrderAuthorizationResource>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        OrderAccessRequirement requirement,
        OrderAuthorizationResource resource)
    {
        var subject = context.User.FindFirstValue("sub");
        var restaurantId = context.User.FindFirstValue("restaurant_id");
        var isOwner =
            Guid.TryParse(subject, out var userId) &&
            ((context.User.IsInRole("Customer") && userId == resource.CustomerUserId) ||
             (context.User.IsInRole("Restaurant") &&
              int.TryParse(restaurantId, out var assignedRestaurantId) &&
              assignedRestaurantId == resource.RestaurantId) ||
             (context.User.IsInRole("Courier") && userId == resource.CourierUserId));

        if (isOwner)
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
