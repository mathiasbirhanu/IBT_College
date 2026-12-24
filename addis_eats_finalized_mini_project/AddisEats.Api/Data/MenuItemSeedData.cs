using AddisEats.Api.Models;

namespace AddisEats.Api.Data;

/// <summary>
/// Seed menu catalogue: six menu items for each of the twelve seeded
/// restaurants (72 items total). All ETB prices are decimals, never doubles.
/// </summary>
internal static class MenuItemSeedData
{
    public const int ItemsPerRestaurant = 6;

    private static readonly (string Name, string Category, string Description, decimal Price)[] Templates =
    [
        ("Doro Wat with Injera", "Ethiopian", "Slow-cooked chicken stew served with injera.", 850m),
        ("Beyaynetu", "Vegetarian", "A colorful selection of Ethiopian lentil and vegetable stews with injera.", 560m),
        ("Kitfo", "Ethiopian", "Seasoned minced beef served with ayib and greens.", 1050m),
        ("Shiro Wat", "Vegetarian", "Ground chickpea stew simmered with berbere and served with injera.", 380m),
        ("Beef Tibs", "Ethiopian", "Sauteed beef cubes with onions, peppers, and rosemary.", 720m),
        ("Firfir", "Breakfast", "Torn injera tossed in spicy berbere sauce.", 320m)
    ];

    public static IReadOnlyList<MenuItem> All { get; } = Create();

    private static IReadOnlyList<MenuItem> Create()
    {
        var items = new List<MenuItem>(RestaurantSeedData.All.Count * ItemsPerRestaurant);
        foreach (var restaurant in RestaurantSeedData.All)
        {
            for (var index = 0; index < Templates.Length; index++)
            {
                var template = Templates[index];
                var price = restaurant.Id == 1
                    ? template.Price
                    : template.Price + ((restaurant.Id - 1) * 10m);
                items.Add(new MenuItem
                {
                    Id = ((restaurant.Id - 1) * ItemsPerRestaurant) + index + 1,
                    RestaurantId = restaurant.Id,
                    Name = template.Name,
                    Category = template.Category,
                    Description = template.Description,
                    Price = price
                });
            }
        }

        return items;
    }
}
