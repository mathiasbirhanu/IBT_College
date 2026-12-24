namespace AddisEats.Api.Models;

/// <summary>
/// Public restaurant representation mapped from the <see cref="Restaurant"/>
/// entity. Collection items omit <see cref="Menu"/> (null is omitted from
/// JSON); the detail endpoint includes the nested menu list, including an
/// empty array when the restaurant has no menu items.
/// </summary>
public sealed record RestaurantDto
{
    /// <summary>Unique restaurant identifier.</summary>
    /// <example>1</example>
    public required int Id { get; init; }

    /// <summary>Restaurant display name.</summary>
    /// <example>Bole Injera House</example>
    public required string Name { get; init; }

    /// <summary>Addis Ababa neighborhood where the restaurant operates.</summary>
    /// <example>Bole</example>
    public required string Area { get; init; }

    /// <summary>Whether the restaurant is currently accepting orders.</summary>
    /// <example>true</example>
    public required bool IsAcceptingOrders { get; init; }

    /// <summary>Nested menu for the detail endpoint; omitted on collection summaries.</summary>
    public IReadOnlyList<MenuItemResponse>? Menu { get; init; }
}
