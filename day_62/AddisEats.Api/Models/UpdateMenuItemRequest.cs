using System.ComponentModel.DataAnnotations;

namespace AddisEats.Api.Models;

/// <summary>Updates the customer-facing details and ETB price of a menu item.</summary>
public sealed record UpdateMenuItemRequest
{
    /// <summary>Dish name shown to Addis Eats customers.</summary>
    /// <example>Doro Wat with Injera</example>
    [Required]
    [StringLength(100)]
    public required string Name { get; init; }

    /// <summary>Menu category used by the Addis Eats catalog.</summary>
    /// <example>Ethiopian</example>
    [Required]
    [StringLength(50)]
    public required string Category { get; init; }

    /// <summary>Customer-facing description of the dish.</summary>
    /// <example>Slow-cooked chicken stew served with fresh injera.</example>
    [Required]
    [StringLength(500)]
    public required string Description { get; init; }

    /// <summary>Price in Ethiopian birr (ETB).</summary>
    /// <example>875</example>
    [Range(0.01, 100000)]
    public decimal Price { get; init; }
}
