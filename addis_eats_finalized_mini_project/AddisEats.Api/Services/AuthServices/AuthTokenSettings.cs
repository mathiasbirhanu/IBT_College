using System.Security.Cryptography;
using Microsoft.IdentityModel.Tokens;

namespace AddisEats.Api.Services.AuthServices;

public sealed class AuthTokenSettings
{
    public const int AccessTokenLifetimeMinutes = 15;
    public const int DefaultRefreshTokenLifetimeDays = 14;

    private AuthTokenSettings(
        string issuer,
        string audience,
        byte[] signingKey,
        TimeSpan refreshTokenLifetime)
    {
        Issuer = issuer;
        Audience = audience;
        SigningKey = new SymmetricSecurityKey(signingKey);
        RefreshTokenLifetime = refreshTokenLifetime;
    }

    public string Issuer { get; }

    public string Audience { get; }

    public SymmetricSecurityKey SigningKey { get; }

    /// <summary>
    /// Refresh-token lifetime. Defaults to 14 days and can be lowered through
    /// <c>Auth:RefreshTokenLifetimeSeconds</c> so the expired-token branch of
    /// the error catalogue can be exercised on a running instance.
    /// </summary>
    public TimeSpan RefreshTokenLifetime { get; }

    public static AuthTokenSettings FromConfiguration(
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var jwtConfiguration = configuration.GetSection("Jwt");
        var issuer = jwtConfiguration["Issuer"];
        var audience = jwtConfiguration["Audience"];
        var signingKeyValue = jwtConfiguration["SigningKey"];

        if (string.IsNullOrWhiteSpace(issuer) || string.IsNullOrWhiteSpace(audience))
        {
            throw new InvalidOperationException(
                "JWT issuer and audience must be configured.");
        }

        byte[] signingKey;
        if (string.IsNullOrWhiteSpace(signingKeyValue))
        {
            if (!environment.IsDevelopment())
            {
                throw new InvalidOperationException(
                    "Jwt:SigningKey must be configured outside Development.");
            }

            // Clean-clone Development start: an ephemeral key keeps the API
            // runnable with no manual secret setup. Tokens do not survive a
            // restart; production deployments must configure a stable key.
            signingKey = RandomNumberGenerator.GetBytes(48);
        }
        else
        {
            try
            {
                signingKey = Convert.FromBase64String(signingKeyValue);
            }
            catch (FormatException exception)
            {
                throw new InvalidOperationException(
                    "Jwt:SigningKey must be a Base64-encoded key of at least 32 bytes.",
                    exception);
            }

            if (signingKey.Length < 32)
            {
                throw new InvalidOperationException(
                    "Jwt:SigningKey must be a Base64-encoded key of at least 32 bytes.");
            }
        }

        var defaultRefreshSeconds = (int)TimeSpan.FromDays(DefaultRefreshTokenLifetimeDays).TotalSeconds;
        var refreshSeconds = configuration.GetValue<int?>(
            "Auth:RefreshTokenLifetimeSeconds",
            defaultRefreshSeconds) ?? defaultRefreshSeconds;
        if (refreshSeconds <= 0)
        {
            throw new InvalidOperationException(
                "Auth:RefreshTokenLifetimeSeconds must be a positive number of seconds.");
        }

        return new AuthTokenSettings(
            issuer,
            audience,
            signingKey,
            TimeSpan.FromSeconds(refreshSeconds));
    }
}
