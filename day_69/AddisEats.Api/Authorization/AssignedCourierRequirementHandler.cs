using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;

namespace AddisEats.Api.Authorization;

public sealed class AssignedCourierRequirementHandler
    : AuthorizationHandler<AssignedCourierRequirement, OrderAuthorizationResource>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        AssignedCourierRequirement requirement,
        OrderAuthorizationResource resource)
    {
        var subject = context.User.FindFirstValue("sub");
        if (context.User.IsInRole("Courier") &&
            Guid.TryParse(subject, out var courierUserId) &&
            courierUserId == resource.CourierUserId)
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
