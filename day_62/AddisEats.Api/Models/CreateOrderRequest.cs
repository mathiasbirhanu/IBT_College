using System.ComponentModel.DataAnnotations;

namespace AddisEats.Api.Models;

/// <summary>Customer contact and items for a new Addis Eats order.</summary>
public sealed record CreateOrderRequest
{
    /// <summary>Restaurant that will prepare the order.</summary>
    /// <example>1</example>
    [Range(1, int.MaxValue)]
    public int RestaurantId { get; init; }

    /// <summary>Synthetic Ethiopian mobile number used for order contact.</summary>
    /// <example>0910000000</example>
    [Required]
    [RegularExpression(@"^(?:\+251|0)(?:7|9)\d{8}$")]
    public required string CustomerPhone { get; init; }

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
