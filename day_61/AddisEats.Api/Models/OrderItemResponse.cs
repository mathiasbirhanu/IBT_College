namespace AddisEats.Api.Models;

/// <summary>One priced menu item included in an order response.</summary>
public sealed record OrderItemResponse
{
    /// <summary>Identifier of the ordered menu item.</summary>
    /// <example>1</example>
    public required int MenuItemId { get; init; }

    /// <summary>Menu item name.</summary>
    /// <example>Doro Wat with Injera</example>
    public required string Name { get; init; }

    /// <summary>Number of portions ordered.</summary>
    /// <example>2</example>
    public required int Quantity { get; init; }

    /// <summary>Price per portion in Ethiopian birr (ETB).</summary>
    /// <example>850</example>
    public required decimal UnitPriceEtb { get; init; }

    /// <summary>Total price for this line in Ethiopian birr (ETB).</summary>
    /// <example>1700</example>
    public required decimal LineTotalEtb { get; init; }
}
