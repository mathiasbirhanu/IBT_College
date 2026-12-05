using AddisEats.Api.Models;

namespace AddisEats.Api.Services.RestaurantServices;

public interface IRestaurantService
{
    IReadOnlyList<RestaurantResponse> GetAll(CancellationToken cancellationToken);
    RestaurantResponse? GetById(int id, CancellationToken cancellationToken);
}
