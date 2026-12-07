using System.Collections.Concurrent;
using System.Diagnostics;
using AddisEats.Api.Authorization;
using AddisEats.Api.Models;
using AddisEats.Api.Notifications.Events;
using AddisEats.Api.Services.MenuItemServices;
using AddisEats.Api.Services.RestaurantServices;

namespace AddisEats.Api.Services.OrderServices;

public sealed class OrderService : IOrderService
{
    private readonly ConcurrentDictionary<int, Order> _orders = new();
    private readonly IRestaurantService _restaurantService;
    private readonly IMenuItemService _menuItemService;
    private readonly IDomainEventPublisher _domainEventPublisher;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger<OrderService> _logger;
    private int _nextOrderId = 1000;

    public OrderService(
        IRestaurantService restaurantService,
        IMenuItemService menuItemService,
        IDomainEventPublisher domainEventPublisher,
        IHttpContextAccessor httpContextAccessor,
        ILogger<OrderService> logger)
    {
        _restaurantService = restaurantService;
        _menuItemService = menuItemService;
        _domainEventPublisher = domainEventPublisher;
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
    }

    public OrderCreationResult Create(
        CreateOrderRequest request,
        int restaurantId,
        Guid customerUserId,
        string customerPhone,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (request.Items is null || request.Items.Count == 0)
        {
            return OrderCreationResult.Rejected(OrderCreationFailure.InvalidItems);
        }

        var restaurant = _restaurantService.GetById(restaurantId, cancellationToken);
        if (restaurant is null)
        {
            return OrderCreationResult.Rejected(OrderCreationFailure.RestaurantNotFound);
        }

        if (!restaurant.IsAcceptingOrders)
        {
            return OrderCreationResult.Rejected(OrderCreationFailure.RestaurantNotAcceptingOrders);
        }

        var orderItems = new List<OrderItem>(request.Items.Count);
        foreach (var requestedItem in request.Items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var menuItem = _menuItemService.GetById(requestedItem.MenuItemId, cancellationToken);
            if (menuItem is null || menuItem.RestaurantId != restaurant.Id)
            {
                return OrderCreationResult.Rejected(OrderCreationFailure.MenuItemNotFound);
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
            return OrderCreationResult.Rejected(OrderCreationFailure.OrderIdConflict);
        }

        var response = ToResponse(order);
        _logger.LogInformation(
            "Created order {OrderId} in restaurant {RestaurantId} with {ItemCount} items (CorrelationId: {CorrelationId})",
            order.Id,
            order.RestaurantId,
            order.Items.Count,
            GetCorrelationId());

        _domainEventPublisher.Publish(new OrderPlacedEvent(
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
            order.CreatedAt));

        return OrderCreationResult.Created(response);
    }

    public OrderResponse? GetById(int id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var found = _orders.TryGetValue(id, out var order);

        _logger.LogDebug(
            "Order lookup completed with {OrderFound} (CorrelationId: {CorrelationId})",
            found,
            GetCorrelationId());

        return found && order is not null ? ToResponse(order) : null;
    }

    public OrderAuthorizationResource? GetAuthorizationResource(
        int id,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return _orders.TryGetValue(id, out var order)
            ? new OrderAuthorizationResource(
                order.CustomerUserId,
                order.RestaurantId,
                order.CourierUserId)
            : null;
    }

    public DeliveryConfirmationInfo? GetDeliveryConfirmation(
        int id,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return _orders.TryGetValue(id, out var order) &&
               order.ConfirmationStoredFileName is { } storedFileName &&
               order.ConfirmationOriginalFileName is { } originalFileName
            ? new DeliveryConfirmationInfo(storedFileName, originalFileName)
            : null;
    }

    public DeliveryConfirmationReplacementResult? ReplaceDeliveryConfirmation(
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
                return null;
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
                _domainEventPublisher.Publish(new DeliveryConfirmedEvent(
                    id,
                    replacement.CustomerUserId,
                    courierUserId,
                    replacement.RestaurantId,
                    replacement.RestaurantName,
                    DateTimeOffset.UtcNow));
                return new DeliveryConfirmationReplacementResult(previous);
            }
        }

        return null;
    }

    public bool AssignCourier(int id, Guid courierUserId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        while (_orders.TryGetValue(id, out var order))
        {
            if (_orders.TryUpdate(id, order with { CourierUserId = courierUserId }, order))
            {
                _domainEventPublisher.Publish(new CourierAssignedEvent(
                    id,
                    order.CustomerUserId,
                    courierUserId,
                    order.RestaurantId,
                    order.RestaurantName,
                    DateTimeOffset.UtcNow));
                return true;
            }
        }

        return false;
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
            Status = "Placed",
            CreatedAt = order.CreatedAt
        };
}
