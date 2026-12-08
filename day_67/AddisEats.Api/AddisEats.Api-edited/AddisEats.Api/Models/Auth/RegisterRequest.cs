using System.ComponentModel.DataAnnotations;

namespace AddisEats.Api.Models.Auth;

/// <summary>Registers a customer account using an Ethiopian mobile number.</summary>
public sealed record RegisterRequest
{
    /// <summary>Mobile number in local or international format, for example +251911234567 or 0911234567.</summary>
    [Required]
    [StringLength(20)]
    public required string PhoneNumber { get; init; }

    /// <summary>Private account password; provide at least 12 characters and do not reuse this documentation example.</summary>
    [Required]
    [MinLength(12)]
    [MaxLength(128)]
    public required string Password { get; init; }

    /// <summary>Optional notification email address. Omitted accounts receive notifications only through channels that do not require email.</summary>
    [EmailAddress]
    [StringLength(254)]
    public string? Email { get; init; }
}
