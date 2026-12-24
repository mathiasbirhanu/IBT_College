using System.ComponentModel.DataAnnotations;
using AddisEats.Api.Validation;

namespace AddisEats.Api.Models.Auth;

/// <summary>Registers a customer account using an Ethiopian mobile number.</summary>
public sealed record RegisterRequest
{
    /// <summary>Mobile number in local or international format, for example +251911234567 or 0911234567.</summary>
    [Required(ErrorMessage = "Phone number is required.")]
    [EthiopianMobile]
    public string PhoneNumber { get; init; } = string.Empty;

    /// <summary>Private account password; provide at least 12 characters and do not reuse this documentation example.</summary>
    [Required(ErrorMessage = "Password is required.")]
    [StringLength(128, MinimumLength = 12, ErrorMessage = "Password must contain between 12 and 128 characters.")]
    public string Password { get; init; } = string.Empty;

    /// <summary>Optional notification email address. Omitted accounts receive notifications only through channels that do not require email.</summary>
    [EmailAddress(ErrorMessage = "Provide a valid email address or omit the field.")]
    [StringLength(254, ErrorMessage = "Email must not exceed 254 characters.")]
    public string? Email { get; init; }
}
