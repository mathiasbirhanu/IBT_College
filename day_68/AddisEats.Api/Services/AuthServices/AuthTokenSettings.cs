using Microsoft.IdentityModel.Tokens;

namespace AddisEats.Api.Services.AuthServices;

public sealed class AuthTokenSettings
{
    public const int AccessTokenLifetimeMinutes = 15;
    public const int RefreshTokenLifetimeDays = 14;

    private AuthTokenSettings(string issuer, string audience, byte[] signingKey)
    {
        Issuer = issuer;
        Audience = audience;
        SigningKey = new SymmetricSecurityKey(signingKey);
    }

    public string Issuer { get; }

    public string Audience { get; }

    public SymmetricSecurityKey SigningKey { get; }

    public static AuthTokenSettings FromConfiguration(IConfiguration configuration)
    {
        var jwtConfiguration = configuration.GetSection("Jwt");
        var issuer = jwtConfiguration["Issuer"];
        var audience = jwtConfiguration["Audience"];
        var signingKeyValue = jwtConfiguration["SigningKey"];

        if (string.IsNullOrWhiteSpace(issuer) ||
            string.IsNullOrWhiteSpace(audience) ||
            string.IsNullOrWhiteSpace(signingKeyValue))
        {
            throw new InvalidOperationException(
                "JWT issuer, audience, and signing key must be configured.");
        }

        byte[] signingKey;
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

        return new AuthTokenSettings(issuer, audience, signingKey);
    }
}
