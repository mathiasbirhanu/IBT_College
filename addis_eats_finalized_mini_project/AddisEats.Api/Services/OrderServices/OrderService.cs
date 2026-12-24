using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading.Channels;
using AddisEats.Api.Authorization;
using AddisEats.Api.Models;
using AddisEats.Api.Notifications.Events;
using AddisEats.Api.Services.MenuItemServices;
using AddisEats.Api.Services.RestaurantServices;

namespace AddisEats.Api.Services.OrderServices;

public sealed class OrderService : IOrderService
{
    private readonly ConcurrentDictionary<int, Order> _orders = new();
    private readonly RestaurantStore _restaurantStore;
    private readonly IMenuItemService _menuItemService;
    private readonly IDomainEventPublisher _domainEventPublisher;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger<OrderService> _logger;
    private int _nextOrderId = 1000;

    public OrderService(
        RestaurantStore restaurantStore,
        IMenuItemService menuItemService,
        IDomainEventPublisher domainEventPublisher,
        IHttpContextAccessor httpContextAccessor,
        ILogger<OrderService> logger)
    {
        _restaurantStore = restaurantStore;
        _menuItemService = menuItemService;
        _domainEventPublisher = domainEventPublisher;
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
    }

    public const int MaxTotalQuantity = 20;

    public async Task<Result<OrderResponse>> Create(
        CreateOrderRequest request,
        int restaurantId,
        Guid customerUserId,
        string customerPhone,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (request.Items is null || request.Items.Count == 0)
        {
            return Result<OrderResponse>.Failure(
                ApiErrorCatalog.InvalidOrderItems,
                "items",
                "At least one valid menu item is required.");
        }

        if (request.Items.Sum(item => item.Quantity) > MaxTotalQuantity)
        {
            return Result<OrderResponse>.Failure(
                ApiErrorCatalog.InvalidOrderItems,
                "items",
                "An order must not contain more than 20 total portions.");
        }

        var restaurant = _restaurantStore.Find(restaurantId);
        if (restaurant is null)
        {
            return Result<OrderResponse>.Failure(ApiErrorCatalog.RestaurantNotFound);
        }

        if (!restaurant.IsAcceptingOrders)
        {
            return Result<OrderResponse>.Failure(ApiErrorCatalog.RestaurantNotAcceptingOrders);
        }

        var orderItems = new List<OrderItem>(request.Items.Count);
        foreach (var requestedItem in request.Items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (requestedItem is null)
            {
                return Result<OrderResponse>.Failure(
                    ApiErrorCatalog.InvalidOrderItems,
                    "items",
                    "Each order item must be a valid item.");
            }

            var menuItemResult = _menuItemService.GetById(requestedItem.MenuItemId, cancellationToken);
            var menuItem = menuItemResult.Value;
            if (menuItemResult.IsFailure || menuItem is null || menuItem.RestaurantId != restaurant.Id)
            {
                return Result<OrderResponse>.Failure(ApiErrorCatalog.MenuItemNotFound);
            }

            var lineTotalEtb = menuItem.Price * requestedItem.Quantity;
            orderItems.Add(new OrderItem(
                menuItem.Id,
                menuItem.Name,
                requestedItem.Quantity,
                menuItem.Price,
                lineTotalEtb));
        }

        var totalEtb = orderItems.Sum(item => item.LineTotalEtb);
        var order = new Order(
            Interlocked.Increment(ref _nextOrderId),
            customerUserId,
            null,
            restaurant.Id,
            restaurant.Name,
            customerPhone,
            request.DeliveryNotes,
            orderItems,
            totalEtb,
            DateTimeOffset.UtcNow);

        if (!_orders.TryAdd(order.Id, order))
        {
            throw new InvalidOperationException("Order identifier collision.");
        }

        var response = ToResponse(order);
        _logger.LogInformation(
            "Created order {OrderId} in restaurant {RestaurantId} with {ItemCount} items (CorrelationId: {CorrelationId})",
            order.Id,
            order.RestaurantId,
            order.Items.Count,
            GetCorrelationId());

        // CancellationToken.None on purpose: the event outlives the request,
        // so a request token must never flow into the bounded event stream.
        await _domainEventPublisher.PublishAsync(
            new OrderPlacedEvent(
                order.Id,
                order.CustomerUserId,
                order.RestaurantId,
                order.RestaurantName,
                order.Items
                    .Select(item => new OrderNotificationItem(
                        item.MenuItemName,
                        item.Quantity,
                        item.LineTotalEtb))
                    .ToArray(),
                order.TotalEtb,
                order.CreatedAt),
            CancellationToken.None);

        return Result<OrderResponse>.Success(response);
    }

    public Result<OrderResponse> GetById(int id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var found = _orders.TryGetValue(id, out var order);

        _logger.LogDebug(
            "Order lookup completed with {OrderFound} (CorrelationId: {CorrelationId})",
            found,
            GetCorrelationId());

        return found && order is not null
            ? Result<OrderResponse>.Success(ToResponse(order))
            : Result<OrderResponse>.Failure(ApiErrorCatalog.OrderNotFound);
    }

    public Result<OrderResponse> UpdateStatus(
        int id,
        OrderStatus status,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        while (_orders.TryGetValue(id, out var order))
        {
            var updated = order with { Status = status };
            if (_orders.TryUpdate(id, updated, order))
            {
                _logger.LogInformation(
                    "Order {OrderId} status changed to {Status} (CorrelationId: {CorrelationId})",
                    id,
                    status,
                    GetCorrelationId());
                return Result<OrderResponse>.Success(ToResponse(updated));
            }
        }

        return Result<OrderResponse>.Failure(ApiErrorCatalog.OrderNotFound);
    }

    public Result<OrderAuthorizationResource> GetAuthorizationResource(
        int id,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return _orders.TryGetValue(id, out var order)
            ? Result<OrderAuthorizationResource>.Success(
                new OrderAuthorizationResource(
                    order.CustomerUserId,
                    order.RestaurantId,
                    order.CourierUserId))
            : Result<OrderAuthorizationResource>.Failure(ApiErrorCatalog.OrderNotFound);
    }

    public Result<DeliveryConfirmationInfo> GetDeliveryConfirmation(
        int id,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return _orders.TryGetValue(id, out var order) &&
               order.ConfirmationStoredFileName is { } storedFileName &&
               order.ConfirmationOriginalFileName is { } originalFileName
            ? Result<DeliveryConfirmationInfo>.Success(
                new DeliveryConfirmationInfo(storedFileName, originalFileName))
            : Result<DeliveryConfirmationInfo>.Failure(ApiErrorCatalog.DeliveryConfirmationNotFound);
    }

    public async Task<Result<DeliveryConfirmationReplacementResult>> ReplaceDeliveryConfirmation(
        int id,
        Guid courierUserId,
        string storedFileName,
        string originalFileName,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        while (_orders.TryGetValue(id, out var order))
        {
            if (order.CourierUserId != courierUserId)
            {
                return Result<DeliveryConfirmationReplacementResult>.Failure(ApiErrorCatalog.Forbidden);
            }

            var previous = order.ConfirmationStoredFileName is { } previousFileName &&
                           order.ConfirmationOriginalFileName is { } previousOriginalFileName
                ? new DeliveryConfirmationInfo(previousFileName, previousOriginalFileName)
                : null;
            var replacement = order with
            {
                ConfirmationStoredFileName = storedFileName,
                ConfirmationOriginalFileName = originalFileName
            };
            if (_orders.TryUpdate(id, replacement, order))
            {
                await _domainEventPublisher.PublishAsync(
                    new DeliveryConfirmedEvent(
                        id,
                        replacement.CustomerUserId,
                        courierUserId,
                        replacement.RestaurantId,
                        replacement.RestaurantName,
                        DateTimeOffset.UtcNow),
                    CancellationToken.None);
                return Result<DeliveryConfirmationReplacementResult>.Success(
                    new DeliveryConfirmationReplacementResult(previous));
            }
        }

        return Result<DeliveryConfirmationReplacementResult>.Failure(ApiErrorCatalog.OrderNotFound);
    }

    public async Task<Result<bool>> AssignCourier(int id, Guid courierUserId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        while (_orders.TryGetValue(id, out var order))
        {
            if (_orders.TryUpdate(id, order with { CourierUserId = courierUserId }, order))
            {
                await _domainEventPublisher.PublishAsync(
                    new CourierAssignedEvent(
                        id,
                        order.CustomerUserId,
                        courierUserId,
                        order.RestaurantId,
                        order.RestaurantName,
                        DateTimeOffset.UtcNow),
                    CancellationToken.None);
                return Result<bool>.Success(true);
            }
        }

        return Result<bool>.Failure(ApiErrorCatalog.OrderNotFound);
    }

    /// <summary>Stored file names currently referenced as delivery confirmations; consumed by the orphaned-file sweeper.</summary>
    public IReadOnlyCollection<string> GetReferencedConfirmationFileNames() =>
        _orders.Values
            .Where(order => order.ConfirmationStoredFileName is not null)
            .Select(order => order.ConfirmationStoredFileName!)
            .ToArray();

    /// <summary>
    /// Lightweight per-restaurant order projection for the daily digest:
    /// order number, placed time, and total — no customer, contact, or item
    /// data leaves the service.
    /// </summary>
    public IReadOnlyList<OrderDigestEntry> GetOrdersForRestaurant(
        int restaurantId,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return _orders.Values
            .Where(order =>
                order.RestaurantId == restaurantId &&
                order.CreatedAt >= fromUtc &&
                order.CreatedAt <= toUtc)
            .OrderBy(order => order.CreatedAt)
            .Select(order => new OrderDigestEntry(order.Id, order.CreatedAt, order.TotalEtb))
            .ToArray();
    }

    private string GetCorrelationId() =>
        _httpContextAccessor.HttpContext?.TraceIdentifier
        ?? Activity.Current?.TraceId.ToString()
        ?? "background";

    private static OrderResponse ToResponse(Order order) =>
        new()
        {
            Id = order.Id,
            RestaurantId = order.RestaurantId,
            RestaurantName = order.RestaurantName,
            Items = order.Items.Select(item => new OrderItemResponse
            {
                MenuItemId = item.MenuItemId,
                Name = item.MenuItemName,
                Quantity = item.Quantity,
                UnitPriceEtb = item.UnitPriceEtb,
                LineTotalEtb = item.LineTotalEtb
            }).ToArray(),
            TotalEtb = order.TotalEtb,
            Currency = "ETB",
            Status = order.Status,
            CreatedAt = order.CreatedAt
        };
}
