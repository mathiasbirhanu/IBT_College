using AddisEats.Api.Models;
using AddisEats.Api.Services.MenuItemServices;

namespace AddisEats.Api.Services.RestaurantServices;

public interface IRestaurantService
{
    CollectionResponse<RestaurantDto> GetAll(
        RestaurantQuery query,
        CancellationToken cancellationToken);
    Result<RestaurantDto> GetById(int id, CancellationToken cancellationToken);
}
