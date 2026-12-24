using System.ComponentModel.DataAnnotations;

namespace AddisEats.Api.Models;

/// <summary>
/// Creates an order through the collection route with the restaurant selected
/// in the body. Order totals are never accepted here; they are computed from
/// server-owned menu prices.
/// </summary>
public sealed record CreateOrderWithRestaurantRequest : IValidatableObject
{
    /// <summary>Identifier of the restaurant accepting the order.</summary>
    /// <example>1</example>
    [Range(1, int.MaxValue, ErrorMessage = "RestaurantId must be a positive restaurant identifier.")]
    public int RestaurantId { get; init; }

    /// <summary>Optional delivery instructions for the restaurant.</summary>
    /// <example>Deliver near Bole Medhanialem gate.</example>
    [StringLength(300, ErrorMessage = "Delivery notes must not exceed 300 characters.")]
    public string? DeliveryNotes { get; init; }

    /// <summary>One or more menu items from the selected restaurant.</summary>
    /// <example>[{"menuItemId":1,"quantity":2}]</example>
    [Required(ErrorMessage = "Items are required.")]
    [MinLength(1, ErrorMessage = "An order must contain at least one item.")]
    [MaxLength(20, ErrorMessage = "An order must contain no more than 20 items.")]
    public IReadOnlyList<CreateOrderItemRequest> Items { get; init; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) =>
        CreateOrderRequest.ValidateItems(Items);
}
