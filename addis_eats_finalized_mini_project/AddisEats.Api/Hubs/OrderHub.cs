using AddisEats.Api.Models.Hubs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using AddisEats.Api.Services.OrderServices;

namespace AddisEats.Api.Hubs;

/// <summary>Client-callback surface for the order status hub.</summary>
public interface IOrderHubClient
{
    /// <summary>Receives one status-change delta for a watched order.</summary>
    Task OrderStatusChanged(OrderStatusUpdateDto update);
}

/// <summary>
/// Live order status hub at /hubs/orders. Connections must be authenticated;
/// the access token is read from the access_token query string for /hubs paths
/// only. Every group join is authorized with the Day 62 order-access resource
/// handler ("OrderAccess" policy) and refused with HubException; a refused
/// join reveals nothing about the order or its owner.
/// </summary>
[Authorize(Roles = "Customer,Restaurant,Courier")]
public sealed class OrderHub : Hub<IOrderHubClient>
{
    private readonly IOrderService _orderService;
    private readonly IAuthorizationService _authorizationService;
    private readonly ILogger<OrderHub> _logger;

    public OrderHub(
        IOrderService orderService,
        IAuthorizationService authorizationService,
        ILogger<OrderHub> logger)
    {
        _orderService = orderService;
        _authorizationService = authorizationService;
        _logger = logger;
    }

    /// <summary>Joins the caller to the status group of one order after authorization.</summary>
    /// <param name="orderId">Order to watch.</param>
    /// <exception cref="HubException">Thrown when the order does not exist or the caller may not access it.</exception>
    public async Task WatchOrder(int orderId)
    {
        var cancellationToken = Context.ConnectionAborted;
        cancellationToken.ThrowIfCancellationRequested();

        var accessResource = _orderService.GetAuthorizationResource(orderId, cancellationToken);
        if (accessResource.IsFailure)
        {
            throw new HubException("Order not found.");
        }

        var authorization = await _authorizationService.AuthorizeAsync(
            Context.User ?? throw new InvalidOperationException(
                "An authorized hub connection always carries an authenticated principal."),
            accessResource.Value!,
            "OrderAccess");
        if (!authorization.Succeeded)
        {
            _logger.LogInformation(
                "Order watch refused for order {OrderId} (ConnectionId: {ConnectionId})",
                orderId,
                Context.ConnectionId);
            throw new HubException("You cannot watch this order.");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(orderId), cancellationToken);
        _logger.LogInformation(
            "Order watch joined for order {OrderId} (ConnectionId: {ConnectionId})",
            orderId,
            Context.ConnectionId);
    }

    /// <summary>Leaves the status group of one order. Leaving never requires authorization.</summary>
    /// <param name="orderId">Order to stop watching.</param>
    public async Task UnwatchOrder(int orderId)
    {
        await Groups.RemoveFromGroupAsync(
            Context.ConnectionId,
            GroupName(orderId),
            Context.ConnectionAborted);
    }

    /// <summary>Group name for one order's status watchers.</summary>
    public static string GroupName(int orderId) => $"order-{orderId}";
}
