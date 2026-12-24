using System.ComponentModel.DataAnnotations;

namespace AddisEats.Api.Models;

/// <summary>Optional delivery instructions and items for a new Addis Eats order.</summary>
public sealed record CreateOrderRequest : IValidatableObject
{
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
        ValidateItems(Items);

    internal static IEnumerable<ValidationResult> ValidateItems(
        IReadOnlyList<CreateOrderItemRequest>? items)
    {
        if (items is null || items.Count == 0)
        {
            yield break;
        }

        var seen = new HashSet<int>();
        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            if (item is null)
            {
                yield return new ValidationResult(
                    "Each order item must be an object.",
                    [$"{nameof(Items)}[{index}]"]);
                continue;
            }

            if (item.MenuItemId > 0 && !seen.Add(item.MenuItemId))
            {
                yield return new ValidationResult(
                    "The same menu item cannot appear more than once in an order.",
                    [$"{nameof(Items)}[{index}].{nameof(CreateOrderItemRequest.MenuItemId)}"]);
            }
        }
    }
}
