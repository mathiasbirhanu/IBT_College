using System.ComponentModel.DataAnnotations;
using AddisEats.Api.Validation;

namespace AddisEats.Api.Models;

/// <summary>
/// Creates a menu item owned by the signed-in restaurant. The price is a
/// single-item ETB listing amount, never an order total.
/// </summary>
public sealed record CreateMenuItemRequest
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

    /// <summary>Unit price in Ethiopian birr (ETB); positive, at most 100,000, and at most two decimal places.</summary>
    /// <example>850.00</example>
    [EtbAmount(ErrorMessage = "PriceEtb must be a positive ETB amount between 1 and 100,000 with at most two decimal places.")]
    public decimal PriceEtb { get; init; }
}
