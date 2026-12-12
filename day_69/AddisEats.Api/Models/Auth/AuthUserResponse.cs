namespace AddisEats.Api.Models.Auth;

/// <summary>Safe profile information for an authenticated Addis Eats account.</summary>
/// <param name="UserId">Opaque account identifier; for example, a generated GUID.</param>
/// <param name="Role">Server-assigned account role, for example Customer.</param>
public sealed record AuthUserResponse(
    Guid UserId,
    string Role);
