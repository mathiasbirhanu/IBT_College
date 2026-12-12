using AddisEats.Api.Models;
using AddisEats.Api.Authorization;
using AddisEats.Api.Services.MenuItemServices;
using AddisEats.Api.Services.FileStorage;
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
    private readonly IFileStorage _fileStorage;

    public MenuItemController(
        IMenuItemService menuItemService,
        IAuthorizationService authorizationService,
        IFileStorage fileStorage)
    {
        _menuItemService = menuItemService;
        _authorizationService = authorizationService;
        _fileStorage = fileStorage;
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

        var updated = await _menuItemService.Update(id, request, cancellationToken);
        if (updated is null)
        {
            return NotFound(CreateProblemDetails(
                StatusCodes.Status404NotFound,
                "Menu item not found.",
                "No menu item exists with the supplied identifier."));
        }

        return Ok(updated);
    }

    /// <summary>Uploads or replaces the public photograph for a menu item owned by the caller.</summary>
    /// <param name="id">Menu item identifier.</param>
    /// <param name="file">JPEG, PNG, or WebP image up to 5 MiB.</param>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="201">The photograph was stored and its public read URL is in Location.</response>
    /// <response code="400">The file is missing, empty, or larger than 5 MiB.</response>
    /// <response code="401">A valid access token is required.</response>
    /// <response code="403">Only the restaurant that owns this menu item may upload its photograph.</response>
    /// <response code="404">No menu item or photograph exists with the supplied identifier.</response>
    /// <response code="413">The multipart request exceeds the request-size limit.</response>
    /// <response code="415">The declared file content type is not allowed.</response>
    /// <response code="422">The file extension or signature is not allowed.</response>
    [HttpPost("{id:int}/photo")]
    [Authorize(Roles = "Restaurant")]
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
    public async Task<IActionResult> UploadPhoto(
        [FromRoute] int id,
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        var menuItem = _menuItemService.GetById(id, cancellationToken);
        if (menuItem is null)
        {
            return NotFound(CreateProblemDetails(
                StatusCodes.Status404NotFound,
                "Menu item not found.",
                "No menu item exists with the supplied identifier."));
        }

        var authorization = await _authorizationService.AuthorizeAsync(
            User,
            new RestaurantAuthorizationResource(menuItem.RestaurantId),
            "OwnRestaurant");
        if (!authorization.Succeeded)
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
            "menu-items",
            cancellationToken);

        var previous = _menuItemService.ReplacePhoto(
            id,
            stored.StoredFileName,
            stored.OriginalFileName,
            cancellationToken);
        if (previous is not null)
        {
            await _fileStorage.DeleteAsync("menu-items", previous.StoredFileName, cancellationToken);
        }

        var response = new PhotoUploadResponse(
            id,
            stored.StoredFileName,
            stored.OriginalFileName,
            stored.SizeBytes);
        return CreatedAtAction(nameof(GetPhoto), new { id }, response);
    }

    /// <summary>Gets the public photograph associated with a menu item.</summary>
    /// <param name="id">Menu item identifier.</param>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="200">The photograph; safe to cache as a public catalog asset.</response>
    /// <response code="404">No menu item photograph exists with the supplied identifier.</response>
    [HttpGet("{id:int}/photo")]
    [AllowAnonymous]
    [Produces("image/jpeg", "image/png", "image/webp")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetPhoto(
        [FromRoute] int id,
        CancellationToken cancellationToken)
    {
        var photo = _menuItemService.GetPhoto(id, cancellationToken);
        if (photo is null)
        {
            return NotFound(CreateProblemDetails(
                StatusCodes.Status404NotFound,
                "Menu item photograph not found.",
                "No public photograph exists for this menu item."));
        }

        var stored = await _fileStorage.OpenReadAsync(
            "menu-items",
            photo.StoredFileName,
            cancellationToken);
        if (stored is null)
        {
            return NotFound(CreateProblemDetails(
                StatusCodes.Status404NotFound,
                "Menu item photograph not found.",
                "No public photograph exists for this menu item."));
        }

        Response.Headers.CacheControl = "public, max-age=86400";
        return File(stored.Value.Content, stored.Value.ContentType);
    }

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
