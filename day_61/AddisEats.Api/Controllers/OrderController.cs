using AddisEats.Api.Models;
using AddisEats.Api.Services.OrderServices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AddisEats.Api.Controllers;

/// <summary>Create and inspect Addis Eats orders.</summary>
[ApiController]
[Route("api/v1/orders")]
[Tags("Orders")]
[Authorize]
public sealed class OrderController : ControllerBase
{
    private readonly IOrderService _orderService;

    public OrderController(IOrderService orderService)
    {
        _orderService = orderService;
    }

    /// <summary>Creates an order using server-computed ETB prices.</summary>
    /// <param name="request">Restaurant, synthetic contact number, and requested items.</param>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="201">Order created; the Location header points to the order.</response>
    /// <response code="400">The request is invalid or contains no items.</response>
    /// <response code="401">A valid access token is required.</response>
    /// <response code="404">The restaurant or one of its menu items was not found.</response>
    /// <response code="409">The restaurant is not accepting orders or the order could not be stored.</response>
    /// <response code="500">An unexpected server error.</response>
    [HttpPost]
    [ProducesResponseType(typeof(OrderResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public ActionResult<OrderResponse> Create(
        [FromBody] CreateOrderRequest request,
        CancellationToken cancellationToken)
    {
        var result = _orderService.Create(request, cancellationToken);
        if (result.Response is not null)
        {
            return CreatedAtAction(
                nameof(GetById),
                new { id = result.Response.Id },
                result.Response);
        }

        switch (result.Failure)
        {
            case OrderCreationFailure.InvalidItems:
                return BadRequest(CreateInvalidItemsProblem());
            case OrderCreationFailure.RestaurantNotFound:
                return NotFound(CreateProblemDetails(
                    StatusCodes.Status404NotFound,
                    "Restaurant not found.",
                    "The requested restaurant does not exist."));
            case OrderCreationFailure.MenuItemNotFound:
                return NotFound(CreateProblemDetails(
                    StatusCodes.Status404NotFound,
                    "Menu item not found.",
                    "One or more items are not available at the requested restaurant."));
            case OrderCreationFailure.RestaurantNotAcceptingOrders:
                return Conflict(CreateProblemDetails(
                    StatusCodes.Status409Conflict,
                    "Restaurant is not accepting orders.",
                    "Choose a restaurant that is currently accepting orders."));
            case OrderCreationFailure.OrderIdConflict:
                return Conflict(CreateProblemDetails(
                    StatusCodes.Status409Conflict,
                    "Order could not be created.",
                    "The order could not be stored. Please try again."));
            default:
                throw new InvalidOperationException("The order service returned an unsupported result.");
        }
    }

    /// <summary>Gets an order without exposing customer contact or delivery-note data.</summary>
    /// <param name="id">Order identifier.</param>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="200">The requested order.</response>
    /// <response code="401">A valid access token is required.</response>
    /// <response code="404">No order exists with the supplied identifier.</response>
    /// <response code="500">An unexpected server error.</response>
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(OrderResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public ActionResult<OrderResponse> GetById(
        [FromRoute] int id,
        CancellationToken cancellationToken)
    {
        var result = _orderService.GetById(id, cancellationToken);
        if (result is null)
        {
            return NotFound(CreateProblemDetails(
                StatusCodes.Status404NotFound,
                "Order not found.",
                "No order exists with the supplied identifier."));
        }

        return Ok(result);
    }

    private ValidationProblemDetails CreateInvalidItemsProblem()
    {
        var problem = new ValidationProblemDetails(new Dictionary<string, string[]>
        {
            ["items"] = ["At least one valid menu item is required."]
        })
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "The order request is invalid.",
            Instance = HttpContext.Request.Path
        };
        problem.Extensions["traceId"] = HttpContext.TraceIdentifier;
        return problem;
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
