using AddisEats.Api.Models;


namespace AddisEats.Api.Services.MenuItemServices;

public sealed class MenuItemService : IMenuItemService
{
    private readonly List<MenuItem> _menuItems = new()
    {
        new MenuItem { Id = 1, Name = "Spaghetti Bolognese", Category = "Pasta", Description = "Classic Italian pasta dish with rich meat sauce.", Price = 12.99m},
        new MenuItem { Id = 2, Name = "Margherita Pizza", Category = "Pizza", Description = "Traditional pizza with fresh tomatoes, mozzarella, and basil.", Price = 10.99m},
        new MenuItem { Id = 3, Name = "Caesar Salad", Category = "Salad", Description = "Crisp romaine lettuce with Caesar dressing, croutons, and Parmesan cheese.", Price = 8.99m}
    };

    public IReadOnlyList<MenuItemResponse> GetAll(
        string? category,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        IEnumerable<MenuItem> items = _menuItems;

        if (string.IsNullOrWhiteSpace(category))
        {
            items = _menuItems;
        }
        else
        {
            items = _menuItems.Where(item =>
                item.Category.Contains(category, StringComparison.OrdinalIgnoreCase));
        }

        return items.Select(ToResponse).ToArray();
    }

    public MenuItemResponse? GetById(int id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var menuItem = _menuItems.Find(item => item.Id == id);
        return menuItem is null ? null : ToResponse(menuItem);
    }

    private static MenuItemResponse ToResponse(MenuItem menuItem) =>
        new(menuItem.Id, menuItem.Name, menuItem.Category, menuItem.Description, menuItem.Price);
}