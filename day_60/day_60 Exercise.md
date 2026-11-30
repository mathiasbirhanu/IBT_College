1: Structured Log Message Templates in Services
Replace all string concatenation (+) and interpolated strings ($"") inside ILogger calls across Services/ with named {PascalCase} message templates:

// Before
_logger.LogInformation($"Order {order.Id} placed for restaurant " + order.RestaurantId);

// After
_logger.LogInformation(
    "Order {OrderId} placed for restaurant {RestaurantId} totaling {TotalEtb} ETB",
    order.Id,
    order.RestaurantId,
    order.TotalEtb);

Check every file in Services/ for _logger.Log calls containing $" or +.

Keep property names consistent across log calls and pass arguments in exact placeholder order.

2: Log Levels in appsettings.json and Single-Request Volume Delta
Set your application namespace to Debug and Microsoft / Microsoft.EntityFrameworkCore to Warning:
{
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft": "Warning",
      "Microsoft.EntityFrameworkCore": "Warning",
      "AddisEats": "Debug"
    }
  }
}
3: Correlation ID Inside OrderService
Ensure CorrelationIdMiddleware opens an ILogger scope containing CorrelationId (and sets TraceIdentifier / X-Correlation-Id), then reference {CorrelationId} in your OrderService log templates and verify the logged value matches the request's correlation ID:
_logger.LogInformation(
    "Computed total {TotalEtb} ETB for order in restaurant {RestaurantId} (CorrelationId: {CorrelationId})",
    totalEtb,
    request.RestaurantId,
    _httpContextAccessor.HttpContext?.TraceIdentifier);

The correlation ID reaches OrderService because middleware attaches it to an ILogger scope and HttpContext.TraceIdentifier at the start of the request pipeline, flowing across the async call chain into the service.

4: Audit One Hour of Logs for PII and Impersonation Vectors (Focus Exercise)
Inspect a full hour of captured log output line by line and flag anything that identifies a person or could be used to act as them:

Identifies a person:

Full names, customer/driver names, user handles/emails, mobile/phone numbers (09..., 07..., +251...), street/kebele/sub-city addresses, national/ID numbers, TIN/tax IDs.

Client IP addresses or User-Agent strings logged alongside an authenticated user or phone/order identifier.

Could be used to act as them (impersonation / session / account takeover risks):

Bearer tokens, JWTs, API keys (X-Api-Key), session cookies, password hashes, OTP/reset codes, or raw Authorization / Cookie headers.

Full request/response bodies containing credentials, tokens, or account-linking identifiers.

Fixes to apply and verify in your logs:

Replace personal contact fields with internal IDs: Log {OrderId}, {RestaurantId}, or {MenuItemId} rather than raw phone numbers, names, addresses, or emails.

Never log credentials, tokens, or raw headers: Strip or redact Authorization, Cookie, and X-Api-Key values—never dump serialized request objects that may carry sensitive fields.

Mask or omit remaining sensitive attributes: If any identifier must appear for troubleshooting, mask it (e.g., +2519****3344) or drop it altogether if a correlation ID and entity ID already pinpoint the trace.

Re-run traffic and re-inspect: Confirm none of the flagged items appear in fresh log output.

5: ProducesResponseType with Exact Body Types on Every Action
Add [ProducesResponseType] to every controller action for every status code it can return, specifying the matching payload type (typeof(...)) or bodyless status:

[HttpPost]
[ProducesResponseType(typeof(OrderDto), StatusCodes.Status201Created)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
public ActionResult<OrderDto> Create([FromBody] CreateOrderRequest request) => ... 
Match every return path (Ok, CreatedAtAction, NotFound, Conflict, ValidationProblem / ProblemDetails) across all controllers.

6: XML Documentation (NoWarn 1591), Order Endpoint Tags, and CreateOrderRequest Examples
Enable XML documentation output and suppress 1591 in your .csproj:

<PropertyGroup>
  <GenerateDocumentationFile>true</GenerateDocumentationFile>
  <NoWarn>$(NoWarn);1591</NoWarn>
</PropertyGroup>

Add <summary> and <response> tags on your order endpoints, and <example> tags on CreateOrderRequest (and nested item DTO) properties:

/// <summary>Creates a new order with server-computed ETB total.</summary>
/// <param name="request">Order target restaurant, contact phone, optional notes, and items.</param>
/// <response code="201">Order created; Location header points to the new order.</response>
/// <response code="400">Invalid request fields or cross-field validation failure.</response>
/// <response code="404">Referenced restaurant or menu item was not found.</response>
/// <response code="409">Order conflicts with current restaurant or item state.</response>
[HttpPost]
[ProducesResponseType(typeof(OrderDto), StatusCodes.Status201Created)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
public ActionResult<OrderDto> Create([FromBody] CreateOrderRequest request) => ...

public sealed class CreateOrderRequest
{
    /// <summary>Target restaurant identifier.</summary>
    /// <example>1</example>
    public int RestaurantId { get; set; }

    /// <summary>Customer mobile number in local or +251 format.</summary>
    /// <example>0911223344</example>
    public string CustomerPhone { get; set; } = string.Empty;

    /// <summary>Optional delivery notes.</summary>
    /// <example>Call on arrival near Bole Medhanialem</example>
    public string? Notes { get; set; }
}

7: Controller Tags, OpenApiInfo, and Grouped Swagger Screenshot
Tag every controller with [Tags("...")], set OpenApiInfo (Title, Version, Description), hook up IncludeXmlComments, and capture a screenshot of the grouped Swagger UI page:

builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Addis Eats API",
        Version = "v1",
        Description = "Endpoints for Addis Eats restaurants, menu items, and orders."
    });

    var xmlFile = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
    var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
    if (File.Exists(xmlPath))
    {
        options.IncludeXmlComments(xmlPath);
    }
});

8: Export docs/openapi.json, Commit, and Import into Postman
Export the OpenAPI spec to docs/openapi.json and commit it to Git (git add docs/openapi.json && git commit -m "chore(openapi): export docs/openapi.json").

Import docs/openapi.json into Postman and run requests against your local server.

Record every endpoint that fails and the exact reason (for example: missing auth header/token, unpopulated path/query parameter, example payload failing validation rules, or base URL/port mismatch).
