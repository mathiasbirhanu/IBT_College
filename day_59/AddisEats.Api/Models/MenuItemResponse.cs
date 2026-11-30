namespace AddisEats.Api.Models;

/// <summary>Represents a menu item returned by the API.</summary>
public sealed record MenuItemResponse(
    int Id,
    string Name,
    string Category,
    string Description,
    decimal Price);
