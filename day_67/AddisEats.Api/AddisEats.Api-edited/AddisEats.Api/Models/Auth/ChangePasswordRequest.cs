using System.ComponentModel.DataAnnotations;

namespace AddisEats.Api.Models.Auth;

/// <summary>Changes the signed-in user's password and revokes their refresh tokens.</summary>
public sealed record ChangePasswordRequest
{
    /// <summary>The private password currently used by the account.</summary>
    [Required]
    [MaxLength(128)]
    public required string CurrentPassword { get; init; }

    /// <summary>Private replacement password; provide at least 12 characters and do not reuse a shared example.</summary>
    [Required]
    [MinLength(12)]
    [MaxLength(128)]
    public required string NewPassword { get; init; }
}
