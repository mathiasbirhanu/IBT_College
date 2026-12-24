using System.Security.Claims;
using AddisEats.Api.Models;
using AddisEats.Api.Models.Auth;
using AddisEats.Api.Services.AuthServices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AddisEats.Api.Controllers;

/// <summary>Register accounts and manage access and refresh tokens.</summary>
[ApiController]
[Route("api/v1")]
[Tags("Authentication")]
[Authorize(Roles = "Customer,Restaurant,Courier")]
[EnableRateLimiting("auth")]
public sealed class AuthController : ControllerBase
{
    private readonly IAuthService _authService;

    public AuthController(IAuthService authService)
    {
        _authService = authService;
    }

    /// <summary>Creates a customer account at POST /api/v1/accounts and returns its safe profile.</summary>
    /// <param name="request">Ethiopian mobile number and password.</param>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="201">The account was created and a safe profile is returned.</response>
    /// <response code="400">The phone number or password is invalid.</response>
    /// <response code="409">An account already uses this phone number.</response>
    [AllowAnonymous]
    [HttpPost("accounts")]
    [ProducesResponseType(typeof(AuthUserResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public ActionResult<AuthUserResponse> Register(
        [FromBody] RegisterRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = _authService.Register(request);
        if (result.IsFailure)
        {
            return ApiProblems.ToResult(HttpContext, result);
        }

        return CreatedAtAction(nameof(GetCurrent), null, result.Value);
    }

    /// <summary>Creates a session token pair at POST /api/v1/sessions.</summary>
    /// <param name="request">Registered mobile number and password.</param>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="200">The credentials are valid and a token pair is returned.</response>
    /// <response code="400">The request is invalid.</response>
    /// <response code="401">The credentials are invalid.</response>
    [AllowAnonymous]
    [HttpPost("sessions")]
    [ProducesResponseType(typeof(TokenPairResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public ActionResult<TokenPairResponse> Login(
        [FromBody] LoginRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = _authService.Login(request);
        return result.IsSuccess
            ? Ok(result.Value)
            : ApiProblems.ToResult(HttpContext, result);
    }

    /// <summary>Issues a fresh token pair at POST /api/v1/tokens.</summary>
    /// <param name="request">The opaque refresh token to rotate.</param>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="200">The refresh token was rotated successfully.</response>
    /// <response code="400">The request is invalid.</response>
    /// <response code="401">The refresh token is invalid, expired, or has already been used.</response>
    [AllowAnonymous]
    [HttpPost("tokens")]
    [ProducesResponseType(typeof(TokenPairResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public ActionResult<TokenPairResponse> Refresh(
        [FromBody] RefreshTokenRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = _authService.Refresh(request.RefreshToken);
        return result.IsSuccess
            ? Ok(result.Value)
            : ApiProblems.ToResult(HttpContext, result);
    }

    /// <summary>Deletes the current session at DELETE /api/v1/sessions/current; repeating is safe.</summary>
    /// <param name="request">The opaque refresh token to revoke.</param>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="204">The token is revoked or was already invalid.</response>
    [AllowAnonymous]
    [HttpDelete("sessions/current")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public IActionResult Logout(
        [FromBody] RefreshTokenRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = _authService.Logout(request.RefreshToken);
        return result.IsFailure
            ? ApiProblems.ToResult(HttpContext, result)
            : NoContent();
    }

    /// <summary>Returns the current account profile at GET /api/v1/accounts/current.</summary>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="200">The user's profile.</response>
    /// <response code="401">A valid access token is required.</response>
    /// <response code="403">The authenticated account does not have an application role.</response>
    [Authorize]
    [HttpGet("accounts/current")]
    [ProducesResponseType(typeof(AuthUserResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public ActionResult<AuthUserResponse> GetCurrent(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!TryGetUserId(out var userId))
        {
            return ApiProblems.ToResult(HttpContext, ApiErrorCatalog.Unauthorized);
        }

        var result = _authService.GetUser(userId);
        return result.IsFailure
            ? ApiProblems.ToResult(HttpContext, result)
            : Ok(result.Value);
    }

    /// <summary>Partially updates the current account at PATCH /api/v1/accounts/current, changing the password and revoking refresh tokens.</summary>
    /// <param name="request">Current and replacement passwords.</param>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="204">The password was changed and refresh tokens were revoked.</response>
    /// <response code="400">The current password is incorrect or the new password is invalid.</response>
    /// <response code="401">A valid access token is required.</response>
    /// <response code="403">The authenticated account does not have an application role.</response>
    [Authorize]
    [HttpPatch("accounts/current")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public IActionResult ChangePassword(
        [FromBody] ChangePasswordRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!TryGetUserId(out var userId))
        {
            return ApiProblems.ToResult(HttpContext, ApiErrorCatalog.Unauthorized);
        }

        var result = _authService.ChangePassword(userId, request);
        return result.IsFailure
            ? ApiProblems.ToResult(HttpContext, result)
            : NoContent();
    }

    private bool TryGetUserId(out Guid userId)
    {
        var subject = User.FindFirstValue("sub");
        return Guid.TryParse(subject, out userId);
    }
}
