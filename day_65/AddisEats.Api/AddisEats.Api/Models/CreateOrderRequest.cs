using System.ComponentModel.DataAnnotations;

namespace AddisEats.Api.Models;

/// <summary>Optional delivery instructions and items for a new Addis Eats order.</summary>
public sealed record CreateOrderRequest
{
    /// <summary>Optional delivery instructions for the restaurant.</summary>
    /// <example>Deliver near Bole Medhanialem gate.</example>
    [MaxLength(300)]
    public string? DeliveryNotes { get; init; }

    /// <summary>One or more menu items from the selected restaurant.</summary>
    /// <example>[{"menuItemId":1,"quantity":2}]</example>
    [Required]
    [MinLength(1)]
    [MaxLength(20)]
    public required IReadOnlyList<CreateOrderItemRequest> Items { get; init; }
}
