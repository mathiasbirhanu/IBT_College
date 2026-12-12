using System.ComponentModel.DataAnnotations;

namespace AddisEats.Api.Models.Auth;

/// <summary>Credentials used to sign in to an Addis Eats account.</summary>
public sealed record LoginRequest
{
    /// <summary>Registered Ethiopian mobile number, for example 0911234567 or +251911234567.</summary>
    [Required]
    [StringLength(20)]
    public required string PhoneNumber { get; init; }

    /// <summary>The private password chosen during registration; never include it in logs or support messages.</summary>
    [Required]
    [MaxLength(128)]
    public required string Password { get; init; }
}
