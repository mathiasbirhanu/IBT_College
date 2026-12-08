using AddisEats.Api.Models.Hubs;
using AddisEats.Api.Notifications.Events;
using Microsoft.AspNetCore.SignalR;

namespace AddisEats.Api.Hubs;

/// <summary>
/// Subscribes to the domain event stream and pushes order status deltas to
/// authorized watcher groups through <see cref="OrderHub"/>. The payload is a
/// change record (order id, change name, server time) — never an order entity
/// and never contact, token, or amount data. Clients refetch full order state
/// over authorized HTTP.
/// </summary>
public sealed class OrderStatusHubBroadcaster : BackgroundService
{
    private static readonly TimeSpan PollDelay = TimeSpan.FromMilliseconds(200);

    private readonly IDomainEventSubscription _subscription;
    private readonly IHubContext<OrderHub, IOrderHubClient> _hubContext;
    private readonly ILogger<OrderStatusHubBroadcaster> _logger;

    public OrderStatusHubBroadcaster(
        InMemoryDomainEventQueue eventQueue,
        IHubContext<OrderHub, IOrderHubClient> hubContext,
        ILogger<OrderStatusHubBroadcaster> logger)
    {
        _subscription = eventQueue.Subscribe();
        _hubContext = hubContext;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (_subscription.TryDequeue(out var domainEvent) && domainEvent is not null)
                {
                    await HandleEventAsync(domainEvent);
                    continue;
                }

                await Task.Delay(PollDelay, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    "Order status broadcaster failed with {ExceptionType}; continuing",
                    exception.GetType().Name);
                await Task.Delay(PollDelay, stoppingToken);
            }
        }
    }

    private async Task HandleEventAsync(object domainEvent)
    {
        var changedAtUtc = DateTimeOffset.UtcNow;
        switch (domainEvent)
        {
            case CourierAssignedEvent assigned:
                await _hubContext.Clients
                    .Group(OrderHub.GroupName(assigned.OrderId))
                    .OrderStatusChanged(new OrderStatusUpdateDto
                    {
                        OrderId = assigned.OrderId,
                        Status = "CourierAssigned",
                        ChangedAtUtc = changedAtUtc
                    });
                _logger.LogInformation(
                    "Order status delta pushed for order {OrderId} (Status: CourierAssigned)",
                    assigned.OrderId);
                break;
            case DeliveryConfirmedEvent confirmed:
                await _hubContext.Clients
                    .Group(OrderHub.GroupName(confirmed.OrderId))
                    .OrderStatusChanged(new OrderStatusUpdateDto
                    {
                        OrderId = confirmed.OrderId,
                        Status = "DeliveryConfirmed",
                        ChangedAtUtc = changedAtUtc
                    });
                _logger.LogInformation(
                    "Order status delta pushed for order {OrderId} (Status: DeliveryConfirmed)",
                    confirmed.OrderId);
                break;
        }
    }
}
