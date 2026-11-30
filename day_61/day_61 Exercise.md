1: User Entity, Roles, and Seeded Users
Add a User entity with an Ethiopian mobile number (+251... or 09.../07... normalized consistently), a PasswordHash string, and a Role (Customer, Restaurant, Courier), plus a RefreshToken record/entity for rotation tracking:
namespace AddisEats.Api.Domain;

public enum UserRole
{
    Customer,
    Restaurant,
    Courier
}

public sealed class User
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string PhoneNumber { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public UserRole Role { get; set; }
}

public sealed class RefreshTokenRecord
{
    public string TokenHash { get; set; } = string.Empty;
    public Guid UserId { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public string? ReplacedByTokenHash { get; set; }
}
Seed one Customer, one Restaurant, and one Courier on startup using ASP.NET Core's PasswordHasher<User> so hashes match runtime verification:
var hasher = new PasswordHasher<User>();

var customer = new User { Id = Guid.NewGuid(), PhoneNumber = "+251911000001", Role = UserRole.Customer };
customer.PasswordHash = hasher.HashPassword(customer, "Passw0rd!1");

var restaurant = new User { Id = Guid.NewGuid(), PhoneNumber = "+251911000002", Role = UserRole.Restaurant };
restaurant.PasswordHash = hasher.HashPassword(restaurant, "Passw0rd!2");

var courier = new User { Id = Guid.NewGuid(), PhoneNumber = "+251911000003", Role = UserRole.Courier };
courier.PasswordHash = hasher.HashPassword(courier, "Passw0rd!3");
2: POST /api/v1/auth/register with PasswordHasher
Hash incoming passwords with PasswordHasher<User>.HashPassword(...), reject duplicate mobile numbers cleanly, and return a safe response DTO (UserResponse containing Id, PhoneNumber, and Role—never Password or PasswordHash):
public sealed record RegisterRequest(
    string PhoneNumber,
    string Password,
    UserRole Role = UserRole.Customer);

public sealed record AuthUserResponse(
    Guid Id,
    string PhoneNumber,
    UserRole Role);

[HttpPost("register")]
[ProducesResponseType(typeof(AuthUserResponse), StatusCodes.Status201Created)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
public ActionResult<AuthUserResponse> Register([FromBody] RegisterRequest request)
{
    var user = new User
    {
        PhoneNumber = request.PhoneNumber.Trim(),
        Role = request.Role
    };
    user.PasswordHash = _passwordHasher.HashPassword(user, request.Password);

    // Persist user; return 409 Conflict if phone already exists
    var response = new AuthUserResponse(user.Id, user.PhoneNumber, user.Role);
    return CreatedAtAction(nameof(Register), new { id = user.Id }, response);
}
nspect the serialized JSON response and confirm neither password nor passwordHash appears anywhere.
3: POST /api/v1/auth/login (15-Minute Access Token + 14-Day Opaque Refresh Token)
Verify credentials with PasswordHasher<User>.VerifyHashedPassword(...), issue a short-lived JWT access token (Expires: DateTime.UtcNow.AddMinutes(15)), and generate a cryptographically random 14-day opaque refresh token (RandomNumberGenerator.Fill(...), base64url-encoded), storing its SHA-256 hash server-side:
public sealed record LoginRequest(string PhoneNumber, string Password);

public sealed record TokenPairResponse(
    string AccessToken,
    int ExpiresInSeconds,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt);

var rawBytes = RandomNumberGenerator.GetBytes(32);
var opaqueRefreshToken = Convert.ToBase64String(rawBytes)
    .Replace('+', '-')
    .Replace('/', '_')
    .TrimEnd('=');

var refreshExpiresAt = DateTimeOffset.UtcNow.AddDays(14);

4: AddJwtBearer Validations, ClockSkew (30s), and UseAuthentication Order
Configure all four core token validation flags (ValidateIssuer, ValidateAudience, ValidateLifetime, ValidateIssuerSigningKey) and set ClockSkew = TimeSpan.FromSeconds(30):

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtSection["Issuer"],
            ValidateAudience = true,
            ValidAudience = jwtSection["Audience"],
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey!)),
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });
Place app.UseAuthentication() before app.UseAuthorization() and after app.UseRouting() (and UseRateLimiter() if present). To confirm the ordering requirement, temporarily place app.UseAuthorization() ahead of app.UseAuthentication() once, call a protected endpoint with a valid token, record the failure/log output, and restore UseAuthentication() before UseAuthorization().

5: [Authorize] and 401 on Order Endpoints
Add [Authorize] to OrdersController (or its protected actions) and include 401 Unauthorized in [ProducesResponseType] attributes:

[ApiController]
[Route("api/v1/orders")]
[Tags("Orders")]
[Authorize]
public sealed class OrdersController : ControllerBase
{
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(OrderDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<OrderDto> GetById([FromRoute] int id) => ...
}
Call an order endpoint with no Authorization header and verify it returns 401 Unauthorized—not 500 Internal Server Error.
6: POST /api/v1/auth/refresh with Token Rotation & Replay Detection (Core Exercise)
Rotation ensures each refresh token is single-use: refreshing issues a new access token + new opaque refresh token, marks the previous refresh token revoked (RevokedAt = DateTimeOffset.UtcNow), and sets ReplacedByTokenHash pointing to the replacement token's hash.

public sealed record RefreshRequest(string RefreshToken);

public Result<TokenPairResponse> Refresh(string refreshToken)
{
    var tokenHash = HashToken(refreshToken);
    var existing = _refreshTokens.FirstOrDefault(t => t.TokenHash == tokenHash);

    if (existing is null)
    {
        return Result<TokenPairResponse>.Failure(
            new ApiError("INVALID_REFRESH_TOKEN", "Refresh token is invalid.", StatusCodes.Status401Unauthorized));
    }

    // Reuse / replay detection: an already-revoked token is being presented again
    if (existing.RevokedAt is not null)
    {
        // Revoke active descendant chain for this user as a defensive measure
        RevokeDescendantTokens(existing);

        return Result<TokenPairResponse>.Failure(
            new ApiError("REFRESH_TOKEN_REUSED", "Refresh token has already been revoked.", StatusCodes.Status401Unauthorized));
    }

    if (existing.ExpiresAt <= DateTimeOffset.UtcNow)
    {
        return Result<TokenPairResponse>.Failure(
            new ApiError("REFRESH_TOKEN_EXPIRED", "Refresh token has expired.", StatusCodes.Status401Unauthorized));
    }

    var user = _users.FirstOrDefault(u => u.Id == existing.UserId);
    if (user is null)
    {
        return Result<TokenPairResponse>.Failure(
            new ApiError("UNAUTHORIZED", "Associated user was not found.", StatusCodes.Status401Unauthorized));
    }

    var newPair = IssueTokenPair(user);
    existing.RevokedAt = DateTimeOffset.UtcNow;
    existing.ReplacedByTokenHash = HashToken(newPair.RefreshToken);

    return Result<TokenPairResponse>.Success(newPair);
}

Test and record replay behavior:

Call POST /api/v1/auth/refresh with refreshToken_1 -> receives 200 OK with accessToken_2 and refreshToken_2; refreshToken_1 is now marked revoked with ReplacedByTokenHash set.

Call POST /api/v1/auth/refresh again using the old refreshToken_1 -> rejected with 401 Unauthorized (REFRESH_TOKEN_REUSED), and record the exact status code and response body.

7: POST /api/v1/auth/logout and Still-Valid Access Token Behavior
Implement POST /api/v1/auth/logout to revoke the supplied refresh token (RevokedAt = DateTimeOffset.UtcNow) so it can no longer mint new access tokens:

[HttpPost("logout")]
[ProducesResponseType(StatusCodes.Status204NoContent)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
public IActionResult Logout([FromBody] RefreshRequest request)
{
    _authService.RevokeRefreshToken(request.RefreshToken);
    return NoContent();
}
Then call a protected endpoint (such as GET /api/v1/orders/1) using the still-unexpired access token in Authorization: Bearer <accessToken>.

One-line explanation: A stateless JWT access token remains valid until its expiration unless token revocation/denylist checks are enforced on bearer validation, whereas revoking the refresh token only blocks issuing new token pairs.

8: Inspecting Your JWT on jwt.io and Claim Visibility
Decode your access token on jwt.io and list every claim in the payload (such as sub / NameIdentifier, role / ClaimTypes.Role, jti, iat, nbf, exp, iss, aud):

Safe to show to the customer: Claims describing their own non-secret identity/session metadata, such as their own user ID (sub), role (role), and token timestamps (iat, nbf, exp).

Avoid exposing or over-sharing: Internal infrastructure identifiers, internal privilege/permission flags, tenant/service routing claims that leak internal architecture, or tokens themselves (since handing over a live bearer token lets anyone holding it act as that user until exp).