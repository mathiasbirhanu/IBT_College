using AddisEats.Api.Models;
using AddisEats.Api.Services.MenuItemServices;
using AddisEats.Api.Services.RestaurantServices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AddisEats.Api.Controllers;

/// <summary>Browse Addis Eats restaurant locations, availability, and menus.</summary>
[ApiController]
[Route("api/v1/restaurants")]
[Tags("Restaurants")]
[Authorize(Roles = "Customer,Restaurant,Courier")]
public sealed class RestaurantController : ControllerBase
{
    private readonly IRestaurantService _restaurantService;
    private readonly IMenuItemService _menuItemService;

    public RestaurantController(
        IRestaurantService restaurantService,
        IMenuItemService menuItemService)
    {
        _restaurantService = restaurantService;
        _menuItemService = menuItemService;
    }

    /// <summary>Lists restaurants in Addis Ababa with optional area, fee, and paging filters.</summary>
    /// <param name="query">Bound query object: area, areas (repeatable), maxFeeEtb, page, limit.</param>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="200">The matching restaurants in the collection envelope.</response>
    /// <response code="400">A query value is invalid, for example page below 1 or limit above 50.</response>
    /// <response code="401">A valid access token is required.</response>
    /// <response code="403">The account role is not permitted to browse restaurants.</response>
    /// <response code="500">An unexpected server error.</response>
    [HttpGet]
    [ProducesResponseType(typeof(CollectionResponse<RestaurantDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public ActionResult<CollectionResponse<RestaurantDto>> GetAll(
        [FromQuery] RestaurantQuery query,
        CancellationToken cancellationToken)
    {
        return Ok(_restaurantService.GetAll(query, cancellationToken));
    }

    /// <summary>Gets a restaurant by its identifier with its nested menu.</summary>
    /// <param name="id">Restaurant identifier.</param>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="200">The requested restaurant and its nested menu (possibly empty).</response>
    /// <response code="401">A valid access token is required.</response>
    /// <response code="403">The account role is not permitted to browse restaurants.</response>
    /// <response code="404">No restaurant exists with the supplied identifier.</response>
    /// <response code="500">An unexpected server error.</response>
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(RestaurantDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public ActionResult<RestaurantDto> GetById(
        [FromRoute] int id,
        CancellationToken cancellationToken)
    {
        var result = _restaurantService.GetById(id, cancellationToken);
        return result.IsFailure
            ? ApiProblems.ToResult(HttpContext, result)
            : Ok(result.Value);
    }

    /// <summary>Gets the nested menu of one restaurant in the shared collection envelope.</summary>
    /// <param name="id">Restaurant identifier.</param>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="200">The restaurant's menu, or an empty collection when it has no items.</response>
    /// <response code="401">A valid access token is required.</response>
    /// <response code="403">The account role is not permitted to browse restaurants.</response>
    /// <response code="404">No restaurant exists with the supplied identifier.</response>
    /// <response code="500">An unexpected server error.</response>
    [HttpGet("{id:int}/menu-items")]
    [ProducesResponseType(typeof(CollectionResponse<MenuItemResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public ActionResult<CollectionResponse<MenuItemResponse>> GetMenuItems(
        [FromRoute] int id,
        CancellationToken cancellationToken)
    {
        var result = _menuItemService.GetByRestaurant(id, cancellationToken);
        return result.IsFailure
            ? ApiProblems.ToResult(HttpContext, result)
            : Ok(result.Value);
    }
}
