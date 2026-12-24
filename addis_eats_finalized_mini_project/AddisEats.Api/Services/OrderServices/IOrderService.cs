using AddisEats.Api.Models;
using AddisEats.Api.Authorization;

namespace AddisEats.Api.Services.OrderServices;

public interface IOrderService
{
    Task<Result<OrderResponse>> Create(
        CreateOrderRequest request,
        int restaurantId,
        Guid customerUserId,
        string customerPhone,
        CancellationToken cancellationToken);
    Result<OrderResponse> GetById(int id, CancellationToken cancellationToken);
    Result<OrderResponse> UpdateStatus(
        int id,
        OrderStatus status,
        CancellationToken cancellationToken);
    Result<OrderAuthorizationResource> GetAuthorizationResource(int id, CancellationToken cancellationToken);
    Result<DeliveryConfirmationInfo> GetDeliveryConfirmation(int id, CancellationToken cancellationToken);
    Task<Result<DeliveryConfirmationReplacementResult>> ReplaceDeliveryConfirmation(
        int id,
        Guid courierUserId,
        string storedFileName,
        string originalFileName,
        CancellationToken cancellationToken);
    Task<Result<bool>> AssignCourier(int id, Guid courierUserId, CancellationToken cancellationToken);

    /// <summary>Stored file names currently referenced as delivery confirmations; consumed by the orphaned-file sweeper.</summary>
    IReadOnlyCollection<string> GetReferencedConfirmationFileNames();

    /// <summary>
    /// Lightweight per-restaurant order projection (order number, placed
    /// time, total) over a UTC window; consumed by the daily digest job.
    /// </summary>
    IReadOnlyList<OrderDigestEntry> GetOrdersForRestaurant(
        int restaurantId,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        CancellationToken cancellationToken);
}

/// <summary>One order in a daily digest; carries no customer or contact data.</summary>
public sealed record OrderDigestEntry(int OrderId, DateTimeOffset CreatedAtUtc, decimal TotalEtb);
