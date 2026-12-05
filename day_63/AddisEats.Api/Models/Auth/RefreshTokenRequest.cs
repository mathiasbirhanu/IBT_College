using System.ComponentModel.DataAnnotations;

namespace AddisEats.Api.Models.Auth;

/// <summary>Requests a new access token using a previously issued refresh token.</summary>
public sealed record RefreshTokenRequest
{
    /// <summary>The opaque refresh token returned by login or refresh; do not share or log it.</summary>
    [Required]
    [MinLength(32)]
    [MaxLength(128)]
    public required string RefreshToken { get; init; }
}
