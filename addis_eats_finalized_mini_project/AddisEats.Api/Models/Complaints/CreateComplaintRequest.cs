using System.ComponentModel.DataAnnotations;

namespace AddisEats.Api.Models.Complaints;

/// <summary>Complaint description submitted by the customer who placed the order.</summary>
public sealed record CreateComplaintRequest
{
    /// <summary>Free-text complaint; required and no longer than 2,000 characters.</summary>
    [Required(ErrorMessage = "Complaint text is required.")]
    [StringLength(2000, MinimumLength = 1, ErrorMessage = "Complaint text must contain between 1 and 2,000 characters.")]
    public string Text { get; init; } = string.Empty;
}
