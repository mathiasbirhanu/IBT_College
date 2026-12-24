using System.Security.Claims;
using AddisEats.Api.Models;
using AddisEats.Api.Models.Complaints;
using AddisEats.Api.Services.ComplaintServices;
using AddisEats.Api.Authorization;
using AddisEats.Api.Services.AuthServices;
using AddisEats.Api.Services.OrderServices;
using AddisEats.Api.Notifications.Channels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AddisEats.Api.Controllers;

/// <summary>Create and inspect Addis Eats orders.</summary>
[ApiController]
[Route("api/v1/orders")]
[Tags("Orders")]
[Authorize(Roles = "Customer,Restaurant,Courier")]
[EnableRateLimiting("orders")]
public sealed class OrdersController : ControllerBase
{
    private readonly IOrderService _orderService;
    private readonly IAuthService _authService;
    private readonly IAuthorizationService _authorizationService;
    private readonly IComplaintService _complaintService;

    // TEMPORARY BENCHMARK HARNESS ("before" state): when enabled by
    // Benchmarks:InlineEmailOnRequestPath=true, the order-confirmation email is
    // awaited inline before the 201 response — reproducing the naive
    // pre-refactor behavior that the Week 14 job system removed. The final
    // code never reads this flag; the constant below is false in the repo.
    public const bool InlineEmailBenchmarkEnabled = false;

    public OrdersController(
        IOrderService orderService,
        IAuthService authService,
        IAuthorizationService authorizationService,
        IComplaintService complaintService)
    {
        _orderService = orderService;
        _authService = authService;
        _authorizationService = authorizationService;
        _complaintService = complaintService;
    }

    /// <summary>Creates an order using server-computed ETB prices.</summary>
    /// <param name="restaurantId">The restaurant selected by the route.</param>
    /// <param name="request">Optional delivery instructions and requested items.</param>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="201">Order created; the Location header points to the order.</response>
    /// <response code="400">The request is invalid or contains no items.</response>
    /// <response code="401">A valid access token is required.</response>
    /// <response code="403">Only a Customer account with the order-creation permission may create orders.</response>
    /// <response code="404">The restaurant or one of its menu items was not found.</response>
    /// <response code="409">The restaurant is not accepting orders or the order could not be stored.</response>
    /// <response code="500">An unexpected server error.</response>
    [HttpPost("/api/v1/restaurants/{restaurantId:int}/orders")]
    [Authorize(Policy = "CreateOrder")]
    [ProducesResponseType(typeof(OrderResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<OrderResponse>> Create(
        [FromRoute] int restaurantId,
        [FromBody] CreateOrderRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var customerUserId))
        {
            return Forbid();
        }

        var customerPhone = _authService.GetContactPhoneNumber(customerUserId);
        if (customerPhone.IsFailure)
        {
            return ApiProblems.ToResult(HttpContext, customerPhone);
        }

        var result = await _orderService.Create(
            request,
            restaurantId,
            customerUserId,
            customerPhone.Value!,
            cancellationToken);
        if (result.IsFailure)
        {
            return ApiProblems.ToResult(HttpContext, result);
        }

        if (InlineEmailBenchmarkEnabled)
        {
#pragma warning disable CS0162 // benchmark harness: reachable when the constant is compiled true
            await SendConfirmationEmailInlineAsync(result.Value!, cancellationToken);
#pragma warning restore CS0162
        }

        return CreatedAtAction(
            nameof(GetById),
            new { id = result.Value!.Id },
            result.Value);
    }

    /// <summary>Gets an order without exposing customer contact or delivery-note data.</summary>
    /// <param name="id">Order identifier.</param>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="200">The requested order.</response>
    /// <response code="401">A valid access token is required.</response>
    /// <response code="403">The caller is not the customer, restaurant, or courier assigned to this order.</response>
    /// <response code="404">No order exists with the supplied identifier.</response>
    /// <response code="500">An unexpected server error.</response>
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(OrderResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<OrderResponse>> GetById(
        [FromRoute] int id,
        CancellationToken cancellationToken)
    {
        var accessResource = _orderService.GetAuthorizationResource(id, cancellationToken);
        if (accessResource.IsFailure)
        {
            return ApiProblems.ToResult(HttpContext, accessResource);
        }

        var authorization = await _authorizationService.AuthorizeAsync(
            User,
            accessResource.Value!,
            "OrderAccess");
        if (!authorization.Succeeded)
        {
            return Forbid();
        }

        var result = _orderService.GetById(id, cancellationToken);
        return result.IsFailure
            ? ApiProblems.ToResult(HttpContext, result)
            : Ok(result.Value);
    }

    /// <summary>Creates an order through the collection route with the restaurant selected in the body.</summary>
    /// <param name="request">Restaurant identifier, optional delivery notes, and requested items.</param>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="201">Order created; the Location header resolves to GET /api/v1/orders/{id}.</response>
    /// <response code="400">The request is invalid or contains no items.</response>
    /// <response code="401">A valid access token is required.</response>
    /// <response code="403">Only a Customer account with the order-creation permission may create orders.</response>
    /// <response code="404">The restaurant or one of its menu items was not found.</response>
    /// <response code="409">The restaurant is not accepting orders.</response>
    /// <response code="500">An unexpected server error.</response>
    [HttpPost]
    [Authorize(Policy = "CreateOrder")]
    [ProducesResponseType(typeof(OrderResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<OrderResponse>> CreateFromBody(
        [FromBody] CreateOrderWithRestaurantRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var customerUserId))
        {
            return Forbid();
        }

        var customerPhone = _authService.GetContactPhoneNumber(customerUserId);
        if (customerPhone.IsFailure)
        {
            return ApiProblems.ToResult(HttpContext, customerPhone);
        }

        var createRequest = new CreateOrderRequest
        {
            DeliveryNotes = request.DeliveryNotes,
            Items = request.Items
        };
        var result = await _orderService.Create(
            createRequest,
            request.RestaurantId,
            customerUserId,
            customerPhone.Value!,
            cancellationToken);
        if (result.IsFailure)
        {
            return ApiProblems.ToResult(HttpContext, result);
        }

        return CreatedAtAction(
            nameof(GetById),
            new { id = result.Value!.Id },
            result.Value);
    }

    /// <summary>Updates an order's lifecycle status; the status is a string enum value.</summary>
    /// <param name="id">Order identifier.</param>
    /// <param name="request">Replacement status, for example Preparing or Cancelled.</param>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="200">The updated order.</response>
    /// <response code="400">The status is missing or not a valid enum value.</response>
    /// <response code="401">A valid access token is required.</response>
    /// <response code="403">The caller is not the customer, restaurant, or courier assigned to this order.</response>
    /// <response code="404">No order exists with the supplied identifier.</response>
    /// <response code="500">An unexpected server error.</response>
    [HttpPatch("{id:int}/status")]
    [ProducesResponseType(typeof(OrderResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<OrderResponse>> UpdateStatus(
        [FromRoute] int id,
        [FromBody] UpdateOrderStatusRequest request,
        CancellationToken cancellationToken)
    {
        var accessResource = _orderService.GetAuthorizationResource(id, cancellationToken);
        if (accessResource.IsFailure)
        {
            return ApiProblems.ToResult(HttpContext, accessResource);
        }

        var authorization = await _authorizationService.AuthorizeAsync(
            User,
            accessResource.Value!,
            "OrderAccess");
        if (!authorization.Succeeded)
        {
            return Forbid();
        }

        var result = _orderService.UpdateStatus(
            id,
            request.Status!.Value,
            cancellationToken);
        return result.IsFailure
            ? ApiProblems.ToResult(HttpContext, result)
            : Ok(result.Value);
    }

    /// <summary>Assigns a provisioned courier to an order at the signed-in restaurant.</summary>
    /// <param name="id">Order identifier.</param>
    /// <param name="courierUserId">Provisioned Courier account identifier.</param>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="204">The courier was assigned to the order.</response>
    /// <response code="400">The supplied account is not a provisioned Courier.</response>
    /// <response code="401">A valid access token is required.</response>
    /// <response code="403">Only the restaurant that owns this order may assign a courier.</response>
    /// <response code="404">The order does not exist.</response>
    /// <response code="500">An unexpected server error.</response>
    [HttpPut("{id:int}/couriers/{courierUserId:guid}")]
    [Authorize(Roles = "Restaurant")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> AssignCourier(
        [FromRoute] int id,
        [FromRoute] Guid courierUserId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var accessResource = _orderService.GetAuthorizationResource(id, cancellationToken);
        if (accessResource.IsFailure)
        {
            return ApiProblems.ToResult(HttpContext, accessResource);
        }

        var authorization = await _authorizationService.AuthorizeAsync(
            User,
            accessResource.Value!,
            "OwnRestaurant");
        if (!authorization.Succeeded)
        {
            return Forbid();
        }

        var courier = _authService.GetUser(courierUserId);
        if (courier.IsFailure ||
            !string.Equals(courier.Value!.Role, "Courier", StringComparison.Ordinal))
        {
            return ApiProblems.ToResult(
                HttpContext,
                ApiErrorCatalog.InvalidCourierAccount,
                new Dictionary<string, string[]>(StringComparer.Ordinal)
                {
                    ["courierUserId"] = ["The supplied account is not a provisioned Courier."]
                });
        }

        var assigned = await _orderService.AssignCourier(id, courierUserId, cancellationToken);
        return assigned.IsFailure
            ? ApiProblems.ToResult(HttpContext, assigned)
            : NoContent();
    }

    /// <summary>Submits a customer complaint against an order and returns 201 immediately.</summary>
    /// <param name="id">Order identifier.</param>
    /// <param name="request">Complaint description.</param>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="201">Complaint stored and queued for review.</response>
    /// <response code="400">Complaint text is missing or exceeds 2,000 characters.</response>
    /// <response code="401">A valid access token is required.</response>
    /// <response code="403">The caller is not the customer who placed this order.</response>
    /// <response code="404">No order exists with the supplied identifier.</response>
    [HttpPost("{id:int}/complaints")]
    [Authorize(Roles = "Customer")]
    [ProducesResponseType(typeof(ComplaintResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<ComplaintResponse>> SubmitComplaint(
        [FromRoute] int id,
        [FromBody] CreateComplaintRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var customerUserId))
        {
            return Forbid();
        }

        var accessResource = _orderService.GetAuthorizationResource(id, cancellationToken);
        if (accessResource.IsFailure)
        {
            return ApiProblems.ToResult(HttpContext, accessResource);
        }

        var authorization = await _authorizationService.AuthorizeAsync(
            User,
            accessResource.Value!,
            "OrderAccess");
        if (!authorization.Succeeded ||
            accessResource.Value!.CustomerUserId != customerUserId)
        {
            return Forbid();
        }

        var result = await _complaintService.SubmitComplaintAsync(
            id,
            customerUserId,
            request.Text,
            cancellationToken);
        return result.IsFailure
            ? ApiProblems.ToResult(HttpContext, result)
            : StatusCode(StatusCodes.Status201Created, result.Value);
    }

    private bool TryGetUserId(out Guid userId) =>
        Guid.TryParse(User.FindFirstValue("sub"), out userId);

    // TEMPORARY BENCHMARK HARNESS ("before" state): composes and awaits the
    // order-confirmation email on the request path through the same
    // development transport (FileEmailSender) the job pipeline uses, so the
    // before/after comparison isolates exactly one difference — where the
    // send runs. Never enabled in the repository; see README "Response
    // times: email off the request path".
    private async Task SendConfirmationEmailInlineAsync(
        OrderResponse order,
        CancellationToken cancellationToken)
    {
        var emailSender = HttpContext.RequestServices.GetRequiredService<IEmailSender>();
        await emailSender.SendAsync(
            new EmailMessage(
                "no-reply@addiseats.example",
                "Addis Eats",
                "order-confirmation@dev.addiseats.invalid",
                $"Addis Eats: order #{order.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)} confirmed",
                HtmlBody: null,
                TextBody: $"Order #{order.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)} at {order.RestaurantName} is confirmed. " +
                          $"Total {order.TotalEtb.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)} ETB. " +
                          "Track the order in your Addis Eats account."),
            cancellationToken);
    }
}
