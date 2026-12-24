using System.ComponentModel.DataAnnotations;
using AddisEats.Api.Validation;

namespace AddisEats.Api.Models.Auth;

/// <summary>Credentials used to sign in to an Addis Eats account.</summary>
public sealed record LoginRequest
{
    /// <summary>Registered Ethiopian mobile number, for example 0911234567 or +251911234567.</summary>
    [Required(ErrorMessage = "Phone number is required.")]
    [EthiopianMobile]
    public string PhoneNumber { get; init; } = string.Empty;

    /// <summary>The private password chosen during registration; never include it in logs or support messages.</summary>
    [Required(ErrorMessage = "Password is required.")]
    [StringLength(128, MinimumLength = 1, ErrorMessage = "Password must contain between 1 and 128 characters.")]
    public string Password { get; init; } = string.Empty;
}
