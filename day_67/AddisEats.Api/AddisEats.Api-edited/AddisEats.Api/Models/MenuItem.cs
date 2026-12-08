namespace AddisEats.Api.Models;

public sealed class MenuItem
{
    public int Id { get; set; }
    public int RestaurantId { get; set; }
    public required string Name { get; set; }
    public required string Category { get; set; }
    public required string Description { get; set; }
    public decimal Price { get; set; }
    public string? PhotoStoredFileName { get; set; }
    public string? PhotoOriginalFileName { get; set; }
}