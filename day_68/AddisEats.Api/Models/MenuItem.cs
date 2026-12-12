namespace AddisEats.Api.Models;

/// <summary>
/// Immutable menu item. Stored in a concurrent dictionary by the menu service
/// and replaced (copy-on-write) on updates, so no singleton ever mutates a
/// shared instance while another request reads it.
/// </summary>
public sealed record MenuItem
{
    public int Id { get; init; }
    public int RestaurantId { get; init; }
    public required string Name { get; init; }
    public required string Category { get; init; }
    public required string Description { get; init; }
    public decimal Price { get; init; }
    public string? PhotoStoredFileName { get; init; }
    public string? PhotoOriginalFileName { get; init; }
}
