using AddisEats.Api.Models;
using AddisEats.Api.Authorization;

namespace AddisEats.Api.Services.OrderServices;

public interface IOrderService
{
    OrderCreationResult Create(
        CreateOrderRequest request,
        int restaurantId,
        Guid customerUserId,
        string customerPhone,
        CancellationToken cancellationToken);
    OrderResponse? GetById(int id, CancellationToken cancellationToken);
    OrderAuthorizationResource? GetAuthorizationResource(int id, CancellationToken cancellationToken);
    bool AssignCourier(int id, Guid courierUserId, CancellationToken cancellationToken);
}
