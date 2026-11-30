namespace AddisEats.Api.Models;

/// <summary>Public details for a restaurant listed by Addis Eats.</summary>
public sealed record RestaurantResponse
{
    /// <summary>Unique restaurant identifier.</summary>
    /// <example>1</example>
    public required int Id { get; init; }

    /// <summary>Restaurant display name.</summary>
    /// <example>Bole Injera House</example>
    public required string Name { get; init; }

    /// <summary>Addis Ababa neighborhood where the restaurant operates.</summary>
    /// <example>Bole Medhanialem</example>
    public required string Area { get; init; }

    /// <summary>Whether the restaurant is currently accepting orders.</summary>
    /// <example>true</example>
    public required bool IsAcceptingOrders { get; init; }
}
