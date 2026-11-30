namespace AddisEats.Api.Models.Auth;

/// <summary>Safe profile information for an authenticated Addis Eats account.</summary>
/// <param name="UserId">Opaque account identifier; for example, a generated GUID.</param>
/// <param name="PhoneNumber">Normalized Ethiopian mobile number, for example +251911234567.</param>
/// <param name="Role">Server-assigned account role, for example Customer.</param>
public sealed record AuthUserResponse(
    Guid UserId,
    string PhoneNumber,
    string Role);
