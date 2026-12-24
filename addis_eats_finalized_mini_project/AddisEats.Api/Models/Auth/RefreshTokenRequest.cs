using System.ComponentModel.DataAnnotations;

namespace AddisEats.Api.Models.Auth;

/// <summary>Requests a new access token using a previously issued refresh token.</summary>
public sealed record RefreshTokenRequest
{
    /// <summary>The opaque refresh token returned by login or refresh; do not share or log it.</summary>
    [Required(ErrorMessage = "Refresh token is required.")]
    [StringLength(128, MinimumLength = 32, ErrorMessage = "Refresh token must contain between 32 and 128 characters.")]
    public string RefreshToken { get; init; } = string.Empty;
}
