using AddisEats.Api.Models;
using AddisEats.Api.Services.RestaurantServices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AddisEats.Api.Controllers;

/// <summary>Browse Addis Eats restaurant locations and order availability.</summary>
[ApiController]
[Route("api/v1/restaurants")]
[Tags("Restaurants")]
[Authorize(Roles = "Customer,Restaurant,Courier")]
public sealed class RestaurantController : ControllerBase
{
    private readonly IRestaurantService _restaurantService;

    public RestaurantController(IRestaurantService restaurantService)
    {
        _restaurantService = restaurantService;
    }

    /// <summary>Lists restaurants in Addis Ababa.</summary>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="200">The restaurant list.</response>
    /// <response code="401">A valid access token is required.</response>
    /// <response code="403">The account role is not permitted to browse restaurants.</response>
    /// <response code="500">An unexpected server error.</response>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<RestaurantResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public ActionResult<IReadOnlyList<RestaurantResponse>> GetAll(
        CancellationToken cancellationToken)
    {
        return Ok(_restaurantService.GetAll(cancellationToken));
    }

    /// <summary>Gets a restaurant by its identifier.</summary>
    /// <param name="id">Restaurant identifier.</param>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="200">The requested restaurant.</response>
    /// <response code="401">A valid access token is required.</response>
    /// <response code="403">The account role is not permitted to browse restaurants.</response>
    /// <response code="404">No restaurant exists with the supplied identifier.</response>
    /// <response code="500">An unexpected server error.</response>
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(RestaurantResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public ActionResult<RestaurantResponse> GetById(
        [FromRoute] int id,
        CancellationToken cancellationToken)
    {
        var result = _restaurantService.GetById(id, cancellationToken);
        if (result is null)
        {
            return NotFound(CreateProblemDetails(
                StatusCodes.Status404NotFound,
                "Restaurant not found.",
                "No restaurant exists with the supplied identifier."));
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
