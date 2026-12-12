using System.Security.Claims;
using AddisEats.Api.Authorization;
using AddisEats.Api.Models;
using AddisEats.Api.Services.FileStorage;
using AddisEats.Api.Services.OrderServices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AddisEats.Api.Controllers;

/// <summary>Upload and read private delivery-confirmation photographs.</summary>
[ApiController]
[Route("api/v1/orders/{id:int}/delivery-confirmation")]
[Tags("Delivery Confirmations")]
[Authorize(Roles = "Courier")]
public sealed class DeliveryConfirmationController : ControllerBase
{
    private readonly IOrderService _orderService;
    private readonly IAuthorizationService _authorizationService;
    private readonly IFileStorage _fileStorage;

    public DeliveryConfirmationController(
        IOrderService orderService,
        IAuthorizationService authorizationService,
        IFileStorage fileStorage)
    {
        _orderService = orderService;
        _authorizationService = authorizationService;
        _fileStorage = fileStorage;
    }

    /// <summary>Uploads or replaces the assigned courier's private delivery proof.</summary>
    /// <param name="id">Order identifier.</param>
    /// <param name="file">JPEG, PNG, or WebP image up to 5 MiB.</param>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="201">The confirmation was stored and its private read URL is in Location.</response>
    /// <response code="400">The file is missing, empty, or larger than 5 MiB.</response>
    /// <response code="401">A valid access token is required.</response>
    /// <response code="403">Only the courier assigned to this order may upload its confirmation.</response>
    /// <response code="404">No order or delivery confirmation exists with the supplied identifier.</response>
    /// <response code="413">The multipart request exceeds the request-size limit.</response>
    /// <response code="415">The declared file content type is not allowed.</response>
    /// <response code="422">The file extension or signature is not allowed.</response>
    [HttpPost]
    [RequestSizeLimit(FileUploadPolicy.MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = FileUploadPolicy.MaxRequestBytes)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(PhotoUploadResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status415UnsupportedMediaType)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> Upload(
        [FromRoute] int id,
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        var resource = _orderService.GetAuthorizationResource(id, cancellationToken);
        if (resource is null)
        {
            return NotFound(CreateProblemDetails(
                StatusCodes.Status404NotFound,
                "Order not found.",
                "No order exists with the supplied identifier."));
        }

        var authorization = await _authorizationService.AuthorizeAsync(
            User,
            resource,
            "AssignedCourier");
        if (!authorization.Succeeded || !TryGetUserId(out var courierUserId))
        {
            return Forbid();
        }

        var validation = await FileUploadValidator.ValidateAsync(file, cancellationToken);
        if (validation.ErrorCode is not null)
        {
            return CreateUploadError(validation.ErrorCode);
        }

        await using var content = file!.OpenReadStream();
        content.Position = 0;
        var stored = await _fileStorage.SaveAsync(
            content,
            validation.Upload!.OriginalFileName,
            validation.Upload.ContentType,
            "courier-confirmations",
            cancellationToken);

        var replacement = await _orderService.ReplaceDeliveryConfirmation(
            id,
            courierUserId,
            stored.StoredFileName,
            stored.OriginalFileName,
            cancellationToken);
        if (replacement is null)
        {
            var currentResource = _orderService.GetAuthorizationResource(id, cancellationToken);
            if (currentResource is null)
            {
                await _fileStorage.DeleteAsync(
                    "courier-confirmations",
                    stored.StoredFileName,
                    cancellationToken);
                return NotFound(CreateProblemDetails(
                    StatusCodes.Status404NotFound,
                    "Order not found.",
                    "No order exists with the supplied identifier."));
            }

            var currentAuthorization = await _authorizationService.AuthorizeAsync(
                User,
                currentResource,
                "AssignedCourier");
            if (!currentAuthorization.Succeeded)
            {
                await _fileStorage.DeleteAsync(
                    "courier-confirmations",
                    stored.StoredFileName,
                    cancellationToken);
                return Forbid();
            }
        }
        else if (replacement.Previous is not null)
        {
            await _fileStorage.DeleteAsync(
                "courier-confirmations",
                replacement.Previous.StoredFileName,
                cancellationToken);
        }

        var response = new PhotoUploadResponse(
            id,
            stored.StoredFileName,
            stored.OriginalFileName,
            stored.SizeBytes);
        return CreatedAtAction(nameof(GetDeliveryConfirmation), new { id }, response);
    }

    /// <summary>Gets the assigned courier's private delivery confirmation without caching.</summary>
    /// <param name="id">Order identifier.</param>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="200">The private delivery confirmation.</response>
    /// <response code="401">A valid access token is required.</response>
    /// <response code="403">Only the courier assigned to this order may read its confirmation.</response>
    /// <response code="404">No order or delivery confirmation exists with the supplied identifier.</response>
    [HttpGet]
    [Produces("image/jpeg", "image/png", "image/webp")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetDeliveryConfirmation(
        [FromRoute] int id,
        CancellationToken cancellationToken)
    {
        var resource = _orderService.GetAuthorizationResource(id, cancellationToken);
        if (resource is null)
        {
            return NotFound(CreateProblemDetails(
                StatusCodes.Status404NotFound,
                "Order not found.",
                "No order exists with the supplied identifier."));
        }

        var authorization = await _authorizationService.AuthorizeAsync(
            User,
            resource,
            "AssignedCourier");
        if (!authorization.Succeeded)
        {
            return Forbid();
        }

        var confirmation = _orderService.GetDeliveryConfirmation(id, cancellationToken);
        if (confirmation is null)
        {
            return NotFound(CreateProblemDetails(
                StatusCodes.Status404NotFound,
                "Delivery confirmation not found.",
                "No delivery confirmation exists for this order."));
        }

        var stored = await _fileStorage.OpenReadAsync(
            "courier-confirmations",
            confirmation.StoredFileName,
            cancellationToken);
        if (stored is null)
        {
            return NotFound(CreateProblemDetails(
                StatusCodes.Status404NotFound,
                "Delivery confirmation not found.",
                "No delivery confirmation exists for this order."));
        }

        return File(stored.Value.Content, stored.Value.ContentType);
    }

    private bool TryGetUserId(out Guid userId) =>
        Guid.TryParse(User.FindFirstValue("sub"), out userId);

    private ObjectResult CreateUploadError(string code)
    {
        var error = ApiErrorCatalog.Get(code);
        return StatusCode(error.StatusCode, new ApiErrorResponse(
            code,
            error.Message,
            HttpContext.TraceIdentifier));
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
