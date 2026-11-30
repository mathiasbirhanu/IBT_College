using AddisEats.Api.Models;

namespace AddisEats.Api.Services.OrderServices;

public interface IOrderService
{
    OrderCreationResult Create(CreateOrderRequest request, CancellationToken cancellationToken);
    OrderResponse? GetById(int id, CancellationToken cancellationToken);
}
