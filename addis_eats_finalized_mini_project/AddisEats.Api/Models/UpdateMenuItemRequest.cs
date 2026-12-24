using System.ComponentModel.DataAnnotations;

namespace AddisEats.Api.Models;

/// <summary>Updates the customer-facing text details of a menu item.</summary>
public sealed record UpdateMenuItemRequest
{
    /// <summary>Dish name shown to Addis Eats customers.</summary>
    /// <example>Doro Wat with Injera</example>
    [Required(ErrorMessage = "Name is required.")]
    [StringLength(100, MinimumLength = 1, ErrorMessage = "Name must contain between 1 and 100 characters.")]
    public string Name { get; init; } = string.Empty;

    /// <summary>Menu category used by the Addis Eats catalog.</summary>
    /// <example>Ethiopian</example>
    [Required(ErrorMessage = "Category is required.")]
    [StringLength(50, MinimumLength = 1, ErrorMessage = "Category must contain between 1 and 50 characters.")]
    public string Category { get; init; } = string.Empty;

    /// <summary>Customer-facing description of the dish.</summary>
    /// <example>Slow-cooked chicken stew served with fresh injera.</example>
    [Required(ErrorMessage = "Description is required.")]
    [StringLength(500, MinimumLength = 1, ErrorMessage = "Description must contain between 1 and 500 characters.")]
    public string Description { get; init; } = string.Empty;
}
