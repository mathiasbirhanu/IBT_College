namespace AddisEats.Api.Models.Auth;

/// <summary>Short-lived access token and rotating opaque refresh token.</summary>
/// <param name="AccessToken">Signed JWT returned by login or refresh; keep it private.</param>
/// <param name="RefreshToken">Opaque refresh credential returned by login or refresh; keep it private.</param>
/// <param name="ExpiresInSeconds">Access-token lifetime in seconds; currently 900.</param>
/// <param name="RefreshTokenExpiresAt">UTC expiry time for the refresh token, in ISO 8601 format.</param>
public sealed record TokenPairResponse(
    string AccessToken,
    string RefreshToken,
    int ExpiresInSeconds,
    DateTimeOffset RefreshTokenExpiresAt);
