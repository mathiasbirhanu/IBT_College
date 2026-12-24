namespace AddisEats.Api.Models;

/// <summary>Lifecycle state of an order. Serialized as a string by the API.</summary>
public enum OrderStatus
{
    Placed,
    Confirmed,
    Accepted,
    Preparing,
    ReadyForPickup,
    CourierAssigned,
    OutForDelivery,
    DeliveryConfirmed,
    Delivered,
    Cancelled
}
