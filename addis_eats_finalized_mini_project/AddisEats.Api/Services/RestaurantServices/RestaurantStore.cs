using AddisEats.Api.Data;
using AddisEats.Api.Models;

namespace AddisEats.Api.Services.RestaurantServices;

/// <summary>
/// Process-wide read-only restaurant catalogue. Registered as a singleton and
/// consumed by the scoped <see cref="IRestaurantService"/> as well as by the
/// long-lived order/menu services that need restaurant lookups without
/// capturing a scoped dependency.
/// </summary>
public sealed class RestaurantStore
{
    private readonly Restaurant[] _restaurants = RestaurantSeedData.All.ToArray();

    public IReadOnlyList<Restaurant> All => _restaurants;

    public Restaurant? Find(int id) =>
        _restaurants.FirstOrDefault(restaurant => restaurant.Id == id);
}
