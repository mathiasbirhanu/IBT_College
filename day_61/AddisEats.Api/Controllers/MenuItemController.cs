using AddisEats.Api.Models;
using AddisEats.Api.Services.MenuItemServices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AddisEats.Api.Controllers;

/// <summary>Browse Ethiopian dishes available from Addis Eats restaurants.</summary>
[ApiController]
[Route("api/v1/menu-items")]
[Tags("Menu Items")]
[Authorize]
public sealed class MenuItemController : ControllerBase
{
    private readonly IMenuItemService _menuItemService;

    public MenuItemController(IMenuItemService menuItemService)
    {
        _menuItemService = menuItemService;
    }

    /// <summary>Lists menu items, optionally filtered by category.</summary>
    /// <param name="category">Optional category such as Ethiopian or Vegetarian.</param>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="200">The matching menu items.</response>
    /// <response code="401">A valid access token is required.</response>
    /// <response code="500">An unexpected server error.</response>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<MenuItemResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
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
    /// <response code="404">No menu item exists with the supplied identifier.</response>
    /// <response code="500">An unexpected server error.</response>
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(MenuItemResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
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
