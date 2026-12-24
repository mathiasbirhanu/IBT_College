using System.ComponentModel.DataAnnotations;

namespace AddisEats.Api.Models.Auth;

/// <summary>Changes the signed-in user's password and revokes their refresh tokens.</summary>
public sealed record ChangePasswordRequest : IValidatableObject
{
    /// <summary>The private password currently used by the account.</summary>
    [Required(ErrorMessage = "Current password is required.")]
    [StringLength(128, MinimumLength = 1, ErrorMessage = "Current password must contain between 1 and 128 characters.")]
    public string CurrentPassword { get; init; } = string.Empty;

    /// <summary>Private replacement password; provide at least 12 characters and do not reuse a shared example.</summary>
    [Required(ErrorMessage = "New password is required.")]
    [StringLength(128, MinimumLength = 12, ErrorMessage = "New password must contain between 12 and 128 characters.")]
    public string NewPassword { get; init; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!string.IsNullOrEmpty(NewPassword) &&
            string.Equals(NewPassword, CurrentPassword, StringComparison.Ordinal))
        {
            yield return new ValidationResult(
                "The new password must be different from the current password.",
                [nameof(NewPassword)]);
        }
    }
}
