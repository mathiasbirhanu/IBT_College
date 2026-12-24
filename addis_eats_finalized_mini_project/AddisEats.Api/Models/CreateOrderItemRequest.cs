using System.ComponentModel.DataAnnotations;

namespace AddisEats.Api.Models;

/// <summary>A menu item and quantity requested as part of an order.</summary>
public sealed record CreateOrderItemRequest
{
    /// <summary>Identifier of the menu item at the selected restaurant.</summary>
    /// <example>1</example>
    [Range(1, int.MaxValue, ErrorMessage = "MenuItemId must be a positive menu item identifier.")]
    public int MenuItemId { get; init; }

    /// <summary>Number of portions to order.</summary>
    /// <example>2</example>
    [Range(1, 20, ErrorMessage = "Quantity must be between 1 and 20.")]
    public int Quantity { get; init; }
}
