using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AddisEats.Api.Models.Auth;
using AddisEats.Api.Models.Identity;
using AddisEats.Api.Notifications;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;

namespace AddisEats.Api.Services.AuthServices;

public sealed class AuthService : IAuthService, IUserNotificationDirectory
{
    private static readonly Regex EthiopianMobileNumberRegex =
        new(@"\A\+251[79]\d{8}\z", RegexOptions.CultureInvariant);

    private static readonly Regex EmailAddressRegex =
        new(@"\A[^@\s]+@[^@\s]+\.[^@\s]+\z", RegexOptions.CultureInvariant);

    private readonly object _sync = new();
    private readonly Dictionary<string, User> _usersByPhone = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, User> _usersById = [];
    private readonly Dictionary<string, RefreshTokenRecord> _refreshTokens =
        new(StringComparer.Ordinal);
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly AuthTokenSettings _tokenSettings;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger<AuthService> _logger;
    private readonly User _dummyUser;
    private readonly string _dummyPasswordHash;

    public AuthService(
        IPasswordHasher<User> passwordHasher,
        AuthTokenSettings tokenSettings,
        IHttpContextAccessor httpContextAccessor,
        ILogger<AuthService> logger,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        _passwordHasher = passwordHasher;
        _tokenSettings = tokenSettings;
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
        _dummyUser = new User
        {
            Id = Guid.Empty,
            PhoneNumber = string.Empty,
            PasswordHash = string.Empty,
            Role = UserRole.Customer
        };
        _dummyPasswordHash = _passwordHasher.HashPassword(
            _dummyUser,
            Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));

        if (environment.IsDevelopment())
        {
            SeedConfiguredUsers(configuration.GetSection("Auth:SeedUsers"));
        }
    }

    public AuthResult<AuthUserResponse> Register(RegisterRequest request)
    {
        var normalizedPhone = NormalizePhoneNumber(request.PhoneNumber);
        if (normalizedPhone is null)
        {
            return AuthResult<AuthUserResponse>.Failed(AuthFailure.InvalidPhoneNumber);
        }

        if (string.IsNullOrEmpty(request.Password) ||
            request.Password.Length < 12 ||
            request.Password.Length > 128)
        {
            return AuthResult<AuthUserResponse>.Failed(AuthFailure.InvalidPassword);
        }

        string? notificationEmail = null;
        if (!string.IsNullOrWhiteSpace(request.Email))
        {
            notificationEmail = NormalizeEmail(request.Email);
            if (notificationEmail is null)
            {
                return AuthResult<AuthUserResponse>.Failed(AuthFailure.InvalidEmail);
            }
        }

        var user = new User
        {
            PhoneNumber = normalizedPhone,
            Email = notificationEmail,
            PasswordHash = string.Empty,
            Role = UserRole.Customer
        };
        user.PasswordHash = _passwordHasher.HashPassword(user, request.Password);

        lock (_sync)
        {
            if (_usersByPhone.ContainsKey(normalizedPhone))
            {
                return AuthResult<AuthUserResponse>.Failed(AuthFailure.DuplicatePhoneNumber);
            }

            _usersByPhone.Add(normalizedPhone, user);
            _usersById.Add(user.Id, user);
        }

        _logger.LogInformation(
            "User registered with role {Role} (CorrelationId: {CorrelationId})",
            user.Role,
            GetCorrelationId());

        return AuthResult<AuthUserResponse>.Success(ToResponse(user));
    }

    public AuthResult<TokenPairResponse> Login(LoginRequest request)
    {
        if (string.IsNullOrEmpty(request.Password))
        {
            return AuthResult<TokenPairResponse>.Failed(AuthFailure.InvalidCredentials);
        }

        var normalizedPhone = NormalizePhoneNumber(request.PhoneNumber);
        User? user;
        string passwordHash;

        lock (_sync)
        {
            user = normalizedPhone is not null &&
                _usersByPhone.TryGetValue(normalizedPhone, out var foundUser)
                    ? foundUser
                    : null;
            passwordHash = user?.PasswordHash ?? _dummyPasswordHash;
        }

        var verificationResult = _passwordHasher.VerifyHashedPassword(
            user ?? _dummyUser,
            passwordHash,
            request.Password);

        if (user is null || verificationResult == PasswordVerificationResult.Failed)
        {
            return AuthResult<TokenPairResponse>.Failed(AuthFailure.InvalidCredentials);
        }

        TokenPairResponse tokenPair;
        lock (_sync)
        {
            if (!_usersById.TryGetValue(user.Id, out var currentUser) ||
                !string.Equals(currentUser.PasswordHash, passwordHash, StringComparison.Ordinal))
            {
                return AuthResult<TokenPairResponse>.Failed(AuthFailure.InvalidCredentials);
            }

            if (verificationResult == PasswordVerificationResult.SuccessRehashNeeded)
            {
                currentUser.PasswordHash =
                    _passwordHasher.HashPassword(currentUser, request.Password);
            }

            tokenPair = CreateTokenPair(currentUser, DateTimeOffset.UtcNow);
            user = currentUser;
        }

        _logger.LogInformation(
            "User login succeeded with role {Role} (CorrelationId: {CorrelationId})",
            user.Role,
            GetCorrelationId());

        return AuthResult<TokenPairResponse>.Success(tokenPair);
    }

    public AuthResult<TokenPairResponse> Refresh(string refreshToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return AuthResult<TokenPairResponse>.Failed(AuthFailure.InvalidRefreshToken);
        }

        var presentedTokenHash = HashRefreshToken(refreshToken);
        var now = DateTimeOffset.UtcNow;
        AuthFailure? failure = null;
        User? userToRefresh = null;
        TokenPairResponse? tokenPair = null;

        lock (_sync)
        {
            if (!_refreshTokens.TryGetValue(presentedTokenHash, out var storedToken))
            {
                failure = AuthFailure.InvalidRefreshToken;
            }
            else if (storedToken.RevokedAt is not null)
            {
                RevokeActiveDescendants(storedToken, now);
                failure = AuthFailure.ReusedRefreshToken;
            }
            else if (storedToken.ExpiresAt <= now)
            {
                failure = AuthFailure.ExpiredRefreshToken;
            }
            else if (!_usersById.TryGetValue(storedToken.UserId, out userToRefresh))
            {
                failure = AuthFailure.InvalidRefreshToken;
            }
            else
            {
                tokenPair = CreateTokenPair(userToRefresh, now);
                storedToken.RevokedAt = now;
                storedToken.ReplacedByTokenHash = HashRefreshToken(tokenPair.RefreshToken);
            }
        }

        if (failure is not null)
        {
            if (failure == AuthFailure.ReusedRefreshToken)
            {
                _logger.LogWarning(
                    "Refresh token reuse rejected (CorrelationId: {CorrelationId})",
                    GetCorrelationId());
            }

            return AuthResult<TokenPairResponse>.Failed(failure.Value);
        }

        _logger.LogInformation(
            "Refresh token rotated (CorrelationId: {CorrelationId})",
            GetCorrelationId());

        return AuthResult<TokenPairResponse>.Success(tokenPair!);
    }

    public void Logout(string refreshToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return;
        }

        var revokedToken = false;
        var tokenHash = HashRefreshToken(refreshToken);
        lock (_sync)
        {
            if (_refreshTokens.TryGetValue(tokenHash, out var storedToken) &&
                storedToken.RevokedAt is null)
            {
                storedToken.RevokedAt = DateTimeOffset.UtcNow;
                revokedToken = true;
            }
        }

        if (revokedToken)
        {
            _logger.LogInformation(
                "Refresh token revoked (CorrelationId: {CorrelationId})",
                GetCorrelationId());
        }
    }

    public AuthUserResponse? GetUser(Guid userId)
    {
        lock (_sync)
        {
            return _usersById.TryGetValue(userId, out var user) ? ToResponse(user) : null;
        }
    }

    public string? GetContactPhoneNumber(Guid userId)
    {
        lock (_sync)
        {
            return _usersById.TryGetValue(userId, out var user) ? user.PhoneNumber : null;
        }
    }

    public AuthResult<int> ChangePassword(Guid userId, ChangePasswordRequest request)
    {
        int revokedTokenCount;
        lock (_sync)
        {
            if (!_usersById.TryGetValue(userId, out var user))
            {
                return AuthResult<int>.Failed(AuthFailure.UserNotFound);
            }

            var verificationResult = _passwordHasher.VerifyHashedPassword(
                user,
                user.PasswordHash,
                request.CurrentPassword);
            if (verificationResult == PasswordVerificationResult.Failed)
            {
                return AuthResult<int>.Failed(AuthFailure.InvalidCurrentPassword);
            }

            user.PasswordHash = _passwordHasher.HashPassword(user, request.NewPassword);
            revokedTokenCount = 0;
            var revokedAt = DateTimeOffset.UtcNow;
            foreach (var token in _refreshTokens.Values.Where(token => token.UserId == userId))
            {
                if (token.RevokedAt is null)
                {
                    revokedTokenCount++;
                }

                token.RevokedAt ??= revokedAt;
            }
        }

        _logger.LogInformation(
            "Password changed; revoked {RefreshTokenCount} refresh tokens (CorrelationId: {CorrelationId})",
            revokedTokenCount,
            GetCorrelationId());

        return AuthResult<int>.Success(revokedTokenCount);
    }

    private TokenPairResponse CreateTokenPair(User user, DateTimeOffset now)
    {
        var accessTokenExpiresAt = now.AddMinutes(AuthTokenSettings.AccessTokenLifetimeMinutes);
        var tokenId = Guid.NewGuid().ToString("N");
        var claims = new List<Claim>
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString("D")),
            new Claim(JwtRegisteredClaimNames.Jti, tokenId),
            new Claim(
                JwtRegisteredClaimNames.Name,
                GetNonPersonalName(user.Role)),
            new Claim("role", user.Role.ToString()),
            new Claim(
                JwtRegisteredClaimNames.Iat,
                now.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
                ClaimValueTypes.Integer64)
        };
        if (user.Role == UserRole.Customer)
        {
            claims.Add(new Claim("permission", "orders:create"));
        }

        if (user.RestaurantId is not null)
        {
            claims.Add(new Claim("restaurant_id", user.RestaurantId.Value.ToString(CultureInfo.InvariantCulture)));
        }
        var signingCredentials = new SigningCredentials(
            _tokenSettings.SigningKey,
            SecurityAlgorithms.HmacSha256);
        var jwt = new JwtSecurityToken(
            _tokenSettings.Issuer,
            _tokenSettings.Audience,
            claims,
            now.UtcDateTime,
            accessTokenExpiresAt.UtcDateTime,
            signingCredentials);
        var accessToken = new JwtSecurityTokenHandler().WriteToken(jwt);

        var refreshToken = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var refreshTokenExpiresAt = now.AddDays(AuthTokenSettings.RefreshTokenLifetimeDays);
        var refreshTokenHash = HashRefreshToken(refreshToken);
        _refreshTokens.Add(
            refreshTokenHash,
            new RefreshTokenRecord
            {
                TokenHash = refreshTokenHash,
                UserId = user.Id,
                ExpiresAt = refreshTokenExpiresAt
            });

        return new TokenPairResponse(
            accessToken,
            refreshToken,
            (int)TimeSpan.FromMinutes(AuthTokenSettings.AccessTokenLifetimeMinutes).TotalSeconds,
            refreshTokenExpiresAt);
    }

    private void RevokeActiveDescendants(RefreshTokenRecord token, DateTimeOffset revokedAt)
    {
        var nextTokenHash = token.ReplacedByTokenHash;
        var visited = new HashSet<string>(StringComparer.Ordinal);
        while (nextTokenHash is not null &&
               visited.Add(nextTokenHash) &&
               _refreshTokens.TryGetValue(nextTokenHash, out var nextToken))
        {
            nextToken.RevokedAt ??= revokedAt;
            nextTokenHash = nextToken.ReplacedByTokenHash;
        }
    }

    private void SeedConfiguredUsers(IConfigurationSection seedUsers)
    {
        foreach (var seed in seedUsers.GetChildren())
        {
            var phoneNumber = seed["PhoneNumber"];
            var password = seed["Password"];
            var roleValue = seed["Role"];
            var restaurantIdValue = seed["RestaurantId"];
            var email = seed["Email"];
            if (string.IsNullOrWhiteSpace(phoneNumber) ||
                string.IsNullOrEmpty(password) ||
                string.IsNullOrWhiteSpace(roleValue) ||
                password.Length < 12 ||
                password.Length > 128 ||
                !Enum.TryParse<UserRole>(roleValue, ignoreCase: true, out var role) ||
                !Enum.IsDefined(typeof(UserRole), role))
            {
                throw new InvalidOperationException(
                    "Each development Auth:SeedUsers entry requires a valid role, Ethiopian mobile number, and 12-to-128-character password.");
            }

            var normalizedPhone = NormalizePhoneNumber(phoneNumber);
            if (normalizedPhone is null)
            {
                throw new InvalidOperationException(
                    "Each development Auth:SeedUsers entry requires a valid Ethiopian mobile number.");
            }

            string? normalizedEmail = null;
            if (!string.IsNullOrWhiteSpace(email))
            {
                normalizedEmail = NormalizeEmail(email);
                if (normalizedEmail is null)
                {
                    throw new InvalidOperationException(
                        "Development Auth:SeedUsers entries with an Email must provide a valid address.");
                }
            }

            int? restaurantId = null;
            if (role == UserRole.Restaurant)
            {
                if (!int.TryParse(restaurantIdValue, out var parsedRestaurantId) ||
                    parsedRestaurantId <= 0)
                {
                    throw new InvalidOperationException(
                        "Each development Restaurant seed requires a positive Auth:SeedUsers:<index>:RestaurantId.");
                }

                restaurantId = parsedRestaurantId;
            }

            var user = new User
            {
                PhoneNumber = normalizedPhone,
                Email = normalizedEmail,
                PasswordHash = string.Empty,
                Role = role,
                RestaurantId = restaurantId
            };
            user.PasswordHash = _passwordHasher.HashPassword(user, password);

            lock (_sync)
            {
                if (_usersByPhone.ContainsKey(normalizedPhone))
                {
                    throw new InvalidOperationException(
                        "Development Auth:SeedUsers entries must use unique mobile numbers.");
                }

                _usersByPhone.Add(normalizedPhone, user);
                _usersById.Add(user.Id, user);
            }
        }
    }

    private static string? NormalizePhoneNumber(string phoneNumber)
    {
        if (string.IsNullOrWhiteSpace(phoneNumber))
        {
            return null;
        }

        var normalized = phoneNumber.Trim().Replace(" ", string.Empty).Replace("-", string.Empty);
        if (normalized.Length == 10 && normalized[0] == '0')
        {
            normalized = "+251" + normalized.Substring(1);
        }

        return EthiopianMobileNumberRegex.IsMatch(normalized) ? normalized : null;
    }

    private static string? NormalizeEmail(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return null;
        }

        var normalized = email.Trim();
        return normalized.Length <= 254 && EmailAddressRegex.IsMatch(normalized)
            ? normalized
            : null;
    }

    public NotificationContact? GetContact(Guid userId)
    {
        lock (_sync)
        {
            return _usersById.TryGetValue(userId, out var user) ? ToNotificationContact(user) : null;
        }
    }

    public NotificationContact? GetContactByRestaurantId(int restaurantId)
    {
        lock (_sync)
        {
            return _usersById.Values
                .FirstOrDefault(user => user.RestaurantId == restaurantId) is { } user
                ? ToNotificationContact(user)
                : null;
        }
    }

    public IReadOnlyList<NotificationContact> GetContactsByRole(UserRole role)
    {
        lock (_sync)
        {
            return _usersById.Values
                .Where(user => user.Role == role)
                .Select(ToNotificationContact)
                .ToArray();
        }
    }

    private static NotificationContact ToNotificationContact(User user) =>
        new(user.Id, user.Email, user.PhoneNumber, user.Role, user.RestaurantId);

    private static string HashRefreshToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string GetNonPersonalName(UserRole role) => role switch
    {
        UserRole.Customer => "Addis Eats Customer",
        UserRole.Restaurant => "Addis Eats Restaurant",
        UserRole.Courier => "Addis Eats Courier",
        _ => "Addis Eats User"
    };

    private static AuthUserResponse ToResponse(User user) =>
        new(user.Id, user.Role.ToString());

    private string GetCorrelationId() =>
        _httpContextAccessor.HttpContext?.TraceIdentifier ?? "background";
}
