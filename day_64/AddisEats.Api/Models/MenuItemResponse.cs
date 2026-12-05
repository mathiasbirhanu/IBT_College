namespace AddisEats.Api.Models;

/// <summary>Represents an Ethiopian menu item available from an Addis Eats restaurant.</summary>
public sealed record MenuItemResponse
{
    /// <summary>Unique identifier for the menu item.</summary>
    /// <example>1</example>
    public required int Id { get; init; }

    /// <summary>Identifier of the restaurant offering this item.</summary>
    /// <example>1</example>
    public required int RestaurantId { get; init; }

    /// <summary>Name of the menu item.</summary>
    /// <example>Doro Wat with Injera</example>
    public required string Name { get; init; }

    /// <summary>Menu category.</summary>
    /// <example>Ethiopian</example>
    public required string Category { get; init; }

    /// <summary>Customer-facing description of the dish.</summary>
    /// <example>Slow-cooked chicken stew served with injera.</example>
    public required string Description { get; init; }

    /// <summary>Price in Ethiopian birr (ETB).</summary>
    /// <example>850</example>
    public required decimal Price { get; init; }
}
