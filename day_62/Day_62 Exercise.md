1. Write Your Own Endpoint Permission Matrix in README.md
Build a permission matrix tailored specifically to your actual routes in AddisEats (for example, /api/v1/menu-items, /api/v1/restaurants, /api/v1/orders, /api/v1/auth/*), listing each endpoint, its authentication requirement, allowed roles, and resource/policy rules:

## Permission Matrix

| Endpoint | Method | Auth Required | Roles / Policies Allowed | Resource / Ownership Check |
| --- | --- | --- | --- | --- |
| `/api/v1/auth/register` | `POST` | No (`[AllowAnonymous]`) | Anonymous / Any | Creates new user account |
| `/api/v1/auth/login` | `POST` | No (`[AllowAnonymous]`) | Anonymous / Any | Verifies credentials and issues tokens |
| `/api/v1/auth/refresh` | `POST` | No (`[AllowAnonymous]`) | Valid refresh token in body | Rotates refresh token and detects reuse |
| `/api/v1/auth/logout` | `POST` | Yes (`[Authorize]`) | Authenticated (`Customer`, `Restaurant`, `Courier`) | Revokes caller's refresh token |
| `/api/v1/menu-items` | `GET` | No (`[AllowAnonymous]`) | Anonymous / Any | Public catalog read |
| `/api/v1/menu-items/{id:int}` | `GET` | No (`[AllowAnonymous]`) | Anonymous / Any | Public single-item read |
| `/api/v1/menu-items` | `POST` | Yes (`VerifiedRestaurant`) | `Restaurant` role + `verified` claim | Creates item on menu |
| `/api/v1/restaurants` | `GET` | No (`[AllowAnonymous]`) | Anonymous / Any | Public restaurant search |
| `/api/v1/restaurants/{id:int}` | `GET` | No (`[AllowAnonymous]`) | Anonymous / Any | Public single-restaurant read |
| `/api/v1/orders/{id:int}` | `GET` | Yes (`[Authorize]`) | `Customer` (owner) or `Restaurant` (target restaurant) | Evaluated via `IAuthorizationService` |
| `/api/v1/orders` | `POST` | Yes (`[Authorize]`) | `Customer` | Associates order with authenticated customer |
| `/api/v1/orders/{id:int}/status` | `PATCH` | Yes (`[Authorize]`) | `Restaurant` or `Courier` (per workflow rules) | Validates state transition and assignment |

2. Controller-Level [Authorize] and [AllowAnonymous] on Public Browse Endpoints
Apply [Authorize] on each API controller class (or keep global authentication active) and mark public catalog/browse actions with [AllowAnonymous]:

[ApiController]
[Route("api/v1/menu-items")]
[Tags("MenuItems")]
[Authorize]
public sealed class MenuItemsController : ControllerBase
{
    [HttpGet]
    [AllowAnonymous]
    public ActionResult<PagedResult<MenuItemDto>> GetAll([FromQuery] MenuQuery query) => ...

    [HttpGet("{id:int}")]
    [AllowAnonymous]
    public ActionResult<MenuItemDto> GetById([FromRoute] int id) => ...

    [HttpPost]
    [Authorize(Policy = "VerifiedRestaurant")]
    public ActionResult<MenuItemDto> Create([FromBody] CreateMenuItemRequest request) => ...
}

Do the same for public browse endpoints on RestaurantsController (GET /api/v1/restaurants and GET /api/v1/restaurants/{id:int}), while keeping auth endpoints (/api/v1/auth/login, /api/v1/auth/register, /api/v1/auth/refresh) open as needed.

3. FallbackPolicy Requiring an Authenticated User
Configure a FallbackPolicy in AddAuthorization so any endpoint without [AllowAnonymous] or explicit authorization requires an authenticated user by default:

builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});
Audit every 401: Hit your endpoints without a bearer token and record every route that now returns 401 Unauthorized.

Decide per endpoint:

Public browse routes (GET /api/v1/menu-items, GET /api/v1/restaurants) or login/register/refresh routes returning 401 means [AllowAnonymous] was missing—add [AllowAnonymous].

Private routes (GET /api/v1/orders/{id:int}, POST /api/v1/orders, POST /api/v1/auth/logout) returning 401 is intentional and correct.

4. [Authorize(Roles = "Restaurant")] on Menu Creation (403 vs. 401)
Protect menu creation with role authorization (and/or the VerifiedRestaurant policy below):

[HttpPost]
[Authorize(Roles = "Restaurant")]
[ProducesResponseType(typeof(MenuItemDto), StatusCodes.Status201Created)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
public ActionResult<MenuItemDto> Create([FromBody] CreateMenuItemRequest request) => ...

Call with a courier token: Returns 403 Forbidden (the token is valid and authenticated, so it is not 401, but the Courier role lacks permission).

Call with no token or invalid token: Returns 401 Unauthorized.

5. OrderOwnerHandler and IAuthorizationService in GetOne
Define a requirement and handler checking whether the current user owns the order (order.CustomerId == currentUserId):
using System.Security.Claims;
using AddisEats.Api.Domain;
using Microsoft.AspNetCore.Authorization;

namespace AddisEats.Api.Authorization;

public sealed record CanAccessOrderRequirement : IAuthorizationRequirement;

public sealed class OrderOwnerHandler : AuthorizationHandler<CanAccessOrderRequirement, Order>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        CanAccessOrderRequirement requirement,
        Order resource)
    {
        var userIdClaim = context.User.FindFirstValue(ClaimTypes.NameIdentifier)
                          ?? context.User.FindFirstValue("sub");

        if (Guid.TryParse(userIdClaim, out var userId) && resource.CustomerId == userId)
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
Register the handler in Program.cs:
builder.Services.AddSingleton<IAuthorizationHandler, OrderOwnerHandler>();

Use IAuthorizationService inside GetOne (GET /api/v1/orders/{id:int}):
[HttpGet("{id:int}")]
[ProducesResponseType(typeof(OrderDto), StatusCodes.Status200OK)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
[ProducesResponseType(StatusCodes.Status404NotFound)]
public async Task<ActionResult<OrderDto>> GetOne(
    [FromRoute] int id,
    [FromServices] IAuthorizationService authorizationService)
{
    var order = _orderService.GetById(id);
    if (order is null)
    {
        return NotFound();
    }

    var authResult = await authorizationService.AuthorizeAsync(
        User,
        order,
        new CanAccessOrderRequirement());

    if (!authResult.Succeeded)
    {
        return Forbid();
    }

    return Ok(order.ToDto());
}
Test two customers: Log in as Customer A and Customer B, create an order as Customer A, then have Customer A call GET /api/v1/orders/{id} (200 OK) and Customer B call GET /api/v1/orders/{id} (403 Forbidden). Record both responses.

6. Second Handler for Restaurant Access Without Interference
Add RestaurantOrderHandler handling the same CanAccessOrderRequirement for Order when the caller is a Restaurant user assigned to resource.RestaurantId:

using System.Security.Claims;
using AddisEats.Api.Domain;
using Microsoft.AspNetCore.Authorization;

namespace AddisEats.Api.Authorization;

public sealed class RestaurantOrderHandler : AuthorizationHandler<CanAccessOrderRequirement, Order>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        CanAccessOrderRequirement requirement,
        Order resource)
    {
        var role = context.User.FindFirstValue(ClaimTypes.Role)
                   ?? context.User.FindFirstValue("role");

        var restaurantIdClaim = context.User.FindFirstValue("restaurant_id");

        if (string.Equals(role, "Restaurant", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(restaurantIdClaim, out var restaurantId) &&
            resource.RestaurantId == restaurantId)
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
Register both handlers:
builder.Services.AddSingleton<IAuthorizationHandler, OrderOwnerHandler>();
builder.Services.AddSingleton<IAuthorizationHandler, RestaurantOrderHandler>();

Why they do not interfere: In ASP.NET Core's authorization pipeline, multiple IAuthorizationHandler implementations for the same IAuthorizationRequirement are evaluated independently—calling context.Succeed(requirement) in one handler succeeds the requirement without short-circuiting or failing the other handler when it does not apply.

7. VerifiedRestaurant Policy (Role + Claim)
Define a named policy requiring both the Restaurant role and a verified=true claim:
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();

    options.AddPolicy("VerifiedRestaurant", policy =>
    {
        policy.RequireAuthenticatedUser();
        policy.RequireRole("Restaurant");
        policy.RequireClaim("verified", "true");
    });
});

Apply it with [Authorize(Policy = "VerifiedRestaurant")].

One-line explanation: [Authorize(Roles = "...")] checks only role claims and cannot express multi-condition policy logic requiring both a role and a specific claim value together.

8. 401 and 403 in ProducesResponseType and Swagger Verification
Add [ProducesResponseType(StatusCodes.Status401Unauthorized)] and [ProducesResponseType(StatusCodes.Status403Forbidden)] to every action requiring authentication or role/policy checks (and 401 where FallbackPolicy applies), then run the app, open /swagger, expand each endpoint, and verify both 401 and 403 appear under its documented responses.