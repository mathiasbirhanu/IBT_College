1. Add SignalR, Write OrderHub with [Authorize], and Map at /hubs/orders
In ASP.NET Core, SignalR is built into the framework (Microsoft.AspNetCore.SignalR), so no extra NuGet package is needed on the server.


using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace OrdersApi.Hubs;

[Authorize]
public sealed class OrderHub : Hub
{
    public static string GroupName(int orderId) => $"order-{orderId}";
}
Register SignalR and map the hub in Program.cs:


using OrdersApi.Hubs;

builder.Services.AddSignalR();

// ... builder.Build() -> app ...

app.UseAuthentication();
app.UseAuthorization();

app.MapHub<OrderHub>("/hubs/orders");
Confirming unauthenticated connections are refused:

Without a valid bearer token (or cookie/auth scheme), the WebSocket/Negotiate handshake to /hubs/orders receives HTTP 401 Unauthorized during negotiation or rejects the connection before OnConnectedAsync runs.

2. JWT Query String Token Scoped to /hubs
Configure JwtBearerEvents.OnMessageReceived in Program.cs so browser/WebSocket clients passing ?access_token=... can authenticate only on /hubs:


using Microsoft.AspNetCore.Authentication.JwtBearer;

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        // Configure TokenValidationParameters here...

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                string? accessToken = context.Request.Query["access_token"];
                PathString path = context.HttpContext.Request.Path;

                if (!string.IsNullOrEmpty(accessToken) &&
                    path.StartsWithSegments("/hubs", StringComparison.OrdinalIgnoreCase))
                {
                    context.Token = accessToken;
                }

                return Task.CompletedTask;
            }
        };
    });
Scoping OnMessageReceived to /hubs prevents bearer tokens in query strings from being logged in web server access logs or leaked in Referer headers across standard HTTP API endpoints.

3. Watch(int orderId) and Pushing Status DTOs from OrderStatusChanged
Define a lightweight status DTO and add Watch(int orderId) to OrderHub:


namespace OrdersApi.Contracts;

public sealed record OrderStatusDto(
    int OrderId,
    string Status,
    DateTimeOffset UpdatedAtUtc);

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using OrdersApi.Contracts;

namespace OrdersApi.Hubs;

[Authorize]
public sealed class OrderHub : Hub
{
    private readonly IOrderAuthorizationService _orderAuth;

    public OrderHub(IOrderAuthorizationService orderAuth)
    {
        _orderAuth = orderAuth;
    }

    public static string GroupName(int orderId) => $"order-{orderId}";

    public async Task Watch(int orderId)
    {
        string? userId = Context.UserIdentifier;
        if (string.IsNullOrEmpty(userId) || !await _orderAuth.CanWatchOrderAsync(orderId, userId, Context.ConnectionAborted))
        {
            throw new HubException("Forbidden: you are not authorized to watch this order.");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(orderId), Context.ConnectionAborted);
    }
}
Push the DTO to the order group inside your OrderStatusChanged event handler:


using Microsoft.AspNetCore.SignalR;
using OrdersApi.Contracts;
using OrdersApi.Hubs;

public sealed class OrderStatusChangedHandler
{
    private readonly IHubContext<OrderHub> _hubContext;

    public OrderStatusChangedHandler(IHubContext<OrderHub> hubContext)
    {
        _hubContext = hubContext;
    }

    public Task HandleAsync(OrderStatusChangedEvent evt, CancellationToken cancellationToken = default)
    {
        var dto = new OrderStatusDto(evt.OrderId, evt.NewStatus, evt.ChangedAtUtc);

        return _hubContext.Clients
            .Group(OrderHub.GroupName(evt.OrderId))
            .SendAsync("OrderStatusChanged", dto, cancellationToken);
    }
}
4, 5, 6 & 7. Module 3 Frontend Client, IDOR Check, Reconnect + Re-Join, and HTTP Refetch
Install @microsoft/signalr in your Module 3 frontend and wire up accessTokenFactory, withAutomaticReconnect, onreconnected group re-join, and an HTTP refetch on reconnect:

JavaScript
import * as signalR from "@microsoft/signalr";

let watchedOrderId = null;

export function createOrderWatcher({ hubUrl, getToken, fetchOrderHttp, onStatusUpdate }) {
  const connection = new signalR.HubConnectionBuilder()
    .withUrl(hubUrl, {
      accessTokenFactory: () => getToken()
    })
    .withAutomaticReconnect([0, 2000, 5000, 10000])
    .configureLogging(signalR.LogLevel.Information)
    .build();

  connection.on("OrderStatusChanged", (statusDto) => {
    onStatusUpdate(statusDto);
  });

  connection.onreconnected(async () => {
    if (watchedOrderId !== null) {
      await connection.invoke("Watch", watchedOrderId);
      const latestOrder = await fetchOrderHttp(watchedOrderId);
      onStatusUpdate({
        orderId: latestOrder.id,
        status: latestOrder.status,
        updatedAtUtc: latestOrder.updatedAtUtc
      });
    }
  });

  async function startAndWatch(orderId) {
    watchedOrderId = orderId;
    if (connection.state === signalR.HubConnectionState.Disconnected) {
      await connection.start();
    }
    await connection.invoke("Watch", orderId);
  }

  return { connection, startAndWatch };
}
Step 5 — Second Customer Calling Watch on First Customer's Order
Before adding the authorization check: Watch(orderId) adds any authenticated connection directly to order-{orderId}, allowing the second customer to subscribe to and receive real-time status updates for another customer's order (an IDOR / broken object-level authorization issue).

After adding the authorization check (_orderAuth.CanWatchOrderAsync): Invoking Watch(orderId) as the second customer throws a HubException (Forbidden: you are not authorized to watch this order.), rejects the invocation on the client, and does not add the connection to the group.

Step 6 — Disabling Network Briefly & onreconnected Re-Join
Without onreconnected re-join: withAutomaticReconnect transitions the client to Reconnecting and re-establishes the hub connection once network connectivity returns, but SignalR groups live on the server per connection—so the client is no longer in order-{orderId} and misses subsequent group pushes.

With onreconnected re-join: Once reconnected, the client invokes Watch(watchedOrderId) again, restoring group membership so live status updates resume automatically.

Step 7 — Refetching the Order Over HTTP After Reconnect
Without refetching over HTTP after reconnecting, you would have missed any order status transitions that occurred while the client was disconnected during the outage.

8. Two-Paragraph README.md Note on Multi-Instance Scaling
Running two or more instances of this API behind a load balancer breaks default in-memory SignalR state in two ways: each server instance tracks its own HubConnections and group memberships locally, and IHubContext<OrderHub>.Clients.Group(...) only broadcasts to connections attached to the instance handling that call. As a result, a client connected to Instance A can miss status updates published from Instance B, or Watch / reconnect handshakes split across instances without shared group/connection coordination.

The fix is called a SignalR backplane (such as the Redis backplane via StackExchange.Redis or the Azure SignalR Service backplane). A backplane uses pub/sub and shared state across all API nodes so messages sent to a group on any instance are fanned out to matching connections on every instance.