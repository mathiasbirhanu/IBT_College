namespace AddisEats.Api.Models.Hubs;

/// <summary>
/// Delta pushed to order watchers over the hub. Carries only the change —
/// never an order record, a token, contact details, or amounts. Clients
/// refetch the full order over authorized HTTP when they need state.
/// </summary>
public sealed record OrderStatusUpdateDto
{
    /// <summary>Order the change applies to; matches the group the client joined.</summary>
    public int OrderId { get; init; }

    /// <summary>Machine-readable change name: "CourierAssigned" or "DeliveryConfirmed".</summary>
    public string Status { get; init; } = string.Empty;

    /// <summary>Server time the change was processed (ISO 8601, UTC).</summary>
    public DateTimeOffset ChangedAtUtc { get; init; }
}
