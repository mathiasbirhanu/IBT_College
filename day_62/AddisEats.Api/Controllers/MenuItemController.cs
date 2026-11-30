using AddisEats.Api.Models;
using AddisEats.Api.Authorization;
using AddisEats.Api.Services.MenuItemServices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AddisEats.Api.Controllers;

/// <summary>Browse Ethiopian dishes available from Addis Eats restaurants.</summary>
[ApiController]
[Route("api/v1/menu-items")]
[Tags("Menu Items")]
[Authorize(Roles = "Customer,Restaurant,Courier")]
public sealed class MenuItemController : ControllerBase
{
    private readonly IMenuItemService _menuItemService;
    private readonly IAuthorizationService _authorizationService;

    public MenuItemController(
        IMenuItemService menuItemService,
        IAuthorizationService authorizationService)
    {
        _menuItemService = menuItemService;
        _authorizationService = authorizationService;
    }

    /// <summary>Lists menu items, optionally filtered by category.</summary>
    /// <param name="category">Optional category such as Ethiopian or Vegetarian.</param>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="200">The matching menu items.</response>
    /// <response code="401">A valid access token is required.</response>
    /// <response code="403">The account role is not permitted to browse menu items.</response>
    /// <response code="500">An unexpected server error.</response>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<MenuItemResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public ActionResult<IReadOnlyList<MenuItemResponse>> GetAll(
        [FromQuery] string? category,
        CancellationToken cancellationToken)
    {
        return Ok(_menuItemService.GetAll(category, cancellationToken));
    }

    /// <summary>Gets a menu item by its identifier.</summary>
    /// <param name="id">Menu item identifier.</param>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="200">The requested menu item.</response>
    /// <response code="401">A valid access token is required.</response>
    /// <response code="403">The account role is not permitted to browse menu items.</response>
    /// <response code="404">No menu item exists with the supplied identifier.</response>
    /// <response code="500">An unexpected server error.</response>
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(MenuItemResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public ActionResult<MenuItemResponse> GetById(
        [FromRoute] int id,
        CancellationToken cancellationToken)
    {
        var result = _menuItemService.GetById(id, cancellationToken);
        if (result is null)
        {
            return NotFound(CreateProblemDetails(
                StatusCodes.Status404NotFound,
                "Menu item not found.",
                "No menu item exists with the supplied identifier."));
        }

        return Ok(result);
    }

    /// <summary>Updates a menu item belonging to the signed-in restaurant.</summary>
    /// <param name="id">Menu item identifier.</param>
    /// <param name="request">Replacement customer-facing menu details.</param>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="200">The menu item was updated.</response>
    /// <response code="400">The replacement menu item is invalid.</response>
    /// <response code="401">A valid access token is required.</response>
    /// <response code="403">Only the restaurant that owns this menu item may update it.</response>
    /// <response code="404">No menu item exists with the supplied identifier.</response>
    /// <response code="500">An unexpected server error.</response>
    [HttpPut("{id:int}")]
    [Authorize(Roles = "Restaurant")]
    [ProducesResponseType(typeof(MenuItemResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<MenuItemResponse>> Update(
        [FromRoute] int id,
        [FromBody] UpdateMenuItemRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var current = _menuItemService.GetById(id, cancellationToken);
        if (current is null)
        {
            return NotFound(CreateProblemDetails(
                StatusCodes.Status404NotFound,
                "Menu item not found.",
                "No menu item exists with the supplied identifier."));
        }

        var authorization = await _authorizationService.AuthorizeAsync(
            User,
            new RestaurantAuthorizationResource(current.RestaurantId),
            "OwnRestaurant");
        if (!authorization.Succeeded)
        {
            return Forbid();
        }

        var updated = _menuItemService.Update(id, request, cancellationToken);
        if (updated is null)
        {
            return NotFound(CreateProblemDetails(
                StatusCodes.Status404NotFound,
                "Menu item not found.",
                "No menu item exists with the supplied identifier."));
        }

        return Ok(updated);
    }

    private ProblemDetails CreateProblemDetails(int status, string title, string detail)
    {
        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = detail,
            Instance = HttpContext.Request.Path
        };
        problem.Extensions["traceId"] = HttpContext.TraceIdentifier;
        return problem;
    }
}
