using System.Security.Claims;
using AddisEats.Api.Models.Auth;
using AddisEats.Api.Services.AuthServices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AddisEats.Api.Controllers;

/// <summary>Register accounts and manage access and refresh tokens.</summary>
[ApiController]
[Route("api/v1/auth")]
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

    /// <summary>Registers a customer account and returns its safe profile.</summary>
    /// <param name="request">Ethiopian mobile number and password.</param>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="201">The account was created and a safe profile is returned.</response>
    /// <response code="400">The phone number or password is invalid.</response>
    /// <response code="409">An account already uses this phone number.</response>
    [AllowAnonymous]
    [HttpPost("register")]
    [ProducesResponseType(typeof(AuthUserResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public ActionResult<AuthUserResponse> Register(
        [FromBody] RegisterRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = _authService.Register(request);
        if (result.Value is not null)
        {
            return CreatedAtAction(nameof(GetMe), null, result.Value);
        }

        return new ActionResult<AuthUserResponse>(FailureResponse(result.Failure!.Value));
    }

    /// <summary>Validates account credentials and issues a new token pair.</summary>
    /// <param name="request">Registered mobile number and password.</param>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="200">The credentials are valid and a token pair is returned.</response>
    /// <response code="400">The request is invalid.</response>
    /// <response code="401">The credentials are invalid.</response>
    [AllowAnonymous]
    [HttpPost("login")]
    [ProducesResponseType(typeof(TokenPairResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public ActionResult<TokenPairResponse> Login(
        [FromBody] LoginRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = _authService.Login(request);
        return result.Value is not null
            ? Ok(result.Value)
            : FailureResponse(result.Failure!.Value);
    }

    /// <summary>Rotates a valid refresh token and issues a fresh access token.</summary>
    /// <param name="request">The opaque refresh token to rotate.</param>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="200">The refresh token was rotated successfully.</response>
    /// <response code="400">The request is invalid.</response>
    /// <response code="401">The refresh token is invalid, expired, or has already been used.</response>
    [AllowAnonymous]
    [HttpPost("refresh")]
    [ProducesResponseType(typeof(TokenPairResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public ActionResult<TokenPairResponse> Refresh(
        [FromBody] RefreshTokenRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = _authService.Refresh(request.RefreshToken);
        return result.Value is not null
            ? Ok(result.Value)
            : FailureResponse(result.Failure!.Value);
    }

    /// <summary>Revokes a refresh token; repeating the request is safe.</summary>
    /// <param name="request">The opaque refresh token to revoke.</param>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="204">The token is revoked or was already invalid.</response>
    [AllowAnonymous]
    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public IActionResult Logout(
        [FromBody] RefreshTokenRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _authService.Logout(request.RefreshToken);
        return NoContent();
    }

    /// <summary>Returns safe profile information for the signed-in user.</summary>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="200">The user's profile.</response>
    /// <response code="401">A valid access token is required.</response>
    /// <response code="403">The authenticated account does not have an application role.</response>
    [Authorize]
    [HttpGet("me")]
    [ProducesResponseType(typeof(AuthUserResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public ActionResult<AuthUserResponse> GetMe(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized(CreateProblemDetails(
                "Unauthorized.",
                "A valid bearer access token is required."));
        }

        var user = _authService.GetUser(userId);
        return user is null
            ? Unauthorized(CreateProblemDetails(
                "Unauthorized.",
                "The authenticated account is no longer available."))
            : Ok(user);
    }

    /// <summary>Changes the signed-in user's password and revokes their refresh tokens.</summary>
    /// <param name="request">Current and replacement passwords.</param>
    /// <param name="cancellationToken">Token used to cancel request processing.</param>
    /// <response code="204">The password was changed and refresh tokens were revoked.</response>
    /// <response code="400">The current password is incorrect or the new password is invalid.</response>
    /// <response code="401">A valid access token is required.</response>
    /// <response code="403">The authenticated account does not have an application role.</response>
    [Authorize]
    [HttpPost("change-password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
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
            return Unauthorized(CreateProblemDetails(
                "Unauthorized.",
                "A valid bearer access token is required."));
        }

        var result = _authService.ChangePassword(userId, request);
        if (result.Failure is null)
        {
            return NoContent();
        }

        if (result.Failure == AuthFailure.InvalidCurrentPassword)
        {
            return BadRequest(new ValidationProblemDetails(
                new Dictionary<string, string[]>
                {
                    ["currentPassword"] = ["The current password is incorrect."]
                })
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "The password change request is invalid.",
                Instance = HttpContext.Request.Path
            });
        }

        return Unauthorized(CreateProblemDetails(
            "Unauthorized.",
            "The authenticated account is no longer available."));
    }

    private ActionResult FailureResponse(AuthFailure failure) => failure switch
    {
        AuthFailure.InvalidPhoneNumber => BadRequest(CreateValidationProblem(
            "phoneNumber",
            "Provide a valid Ethiopian mobile number.")),
        AuthFailure.InvalidEmail => BadRequest(CreateValidationProblem(
            "email",
            "Provide a valid email address or omit the field.")),
        AuthFailure.InvalidPassword => BadRequest(CreateValidationProblem(
            "password",
            "The password must contain between 12 and 128 characters.")),
        AuthFailure.DuplicatePhoneNumber => Conflict(CreateProblemDetails(
            "Account already exists.",
            "An account already uses this phone number.",
            StatusCodes.Status409Conflict)),
        AuthFailure.InvalidCredentials => Unauthorized(CreateProblemDetails(
            "Invalid credentials.",
            "The supplied credentials could not be verified.",
            StatusCodes.Status401Unauthorized,
            "INVALID_CREDENTIALS")),
        AuthFailure.InvalidRefreshToken => Unauthorized(CreateProblemDetails(
            "Invalid refresh token.",
            "The refresh token is invalid.",
            StatusCodes.Status401Unauthorized,
            "INVALID_REFRESH_TOKEN")),
        AuthFailure.ExpiredRefreshToken => Unauthorized(CreateProblemDetails(
            "Expired refresh token.",
            "The refresh token has expired.",
            StatusCodes.Status401Unauthorized,
            "REFRESH_TOKEN_EXPIRED")),
        AuthFailure.ReusedRefreshToken => Unauthorized(CreateProblemDetails(
            "Refresh token already used.",
            "This refresh token has already been used.",
            StatusCodes.Status401Unauthorized,
            "REFRESH_TOKEN_REUSED")),
        AuthFailure.UserNotFound => Unauthorized(CreateProblemDetails(
            "Unauthorized.",
            "The authenticated account is no longer available.",
            StatusCodes.Status401Unauthorized)),
        AuthFailure.InvalidCurrentPassword => BadRequest(CreateValidationProblem(
            "currentPassword",
            "The current password is incorrect.")),
        _ => throw new InvalidOperationException("The authentication service returned an unsupported result.")
    };

    private ValidationProblemDetails CreateValidationProblem(string field, string detail)
    {
        var problem = new ValidationProblemDetails(new Dictionary<string, string[]>
        {
            [field] = [detail]
        })
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "The authentication request is invalid.",
            Instance = HttpContext.Request.Path
        };
        problem.Extensions["traceId"] = HttpContext.TraceIdentifier;
        return problem;
    }

    private ProblemDetails CreateProblemDetails(
        string title,
        string detail,
        int status = StatusCodes.Status401Unauthorized,
        string? code = null)
    {
        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = detail,
            Instance = HttpContext.Request.Path
        };
        problem.Extensions["traceId"] = HttpContext.TraceIdentifier;
        if (code is not null)
        {
            problem.Extensions["code"] = code;
        }

        return problem;
    }

    private bool TryGetUserId(out Guid userId)
    {
        var subject = User.FindFirstValue("sub");
        return Guid.TryParse(subject, out userId);
    }
}
