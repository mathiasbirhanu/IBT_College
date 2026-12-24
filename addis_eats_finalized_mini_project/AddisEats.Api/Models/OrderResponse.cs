using System.ComponentModel.DataAnnotations;

namespace AddisEats.Api.Models;

/// <summary>Order details without customer contact or delivery-note data.</summary>
public sealed record OrderResponse
{
    /// <summary>Unique order identifier.</summary>
    /// <example>1001</example>
    public required int Id { get; init; }

    /// <summary>Restaurant identifier.</summary>
    /// <example>1</example>
    public required int RestaurantId { get; init; }

    /// <summary>Restaurant preparing the order.</summary>
    /// <example>Bole Injera House</example>
    public required string RestaurantName { get; init; }

    /// <summary>Items and prices included in this order.</summary>
    /// <example>[{"menuItemId":1,"name":"Doro Wat with Injera","quantity":2,"unitPriceEtb":850,"lineTotalEtb":1700}]</example>
    [MaxLength(20)]
    public required IReadOnlyList<OrderItemResponse> Items { get; init; }

    /// <summary>Order total in Ethiopian birr.</summary>
    /// <example>1700</example>
    public required decimal TotalEtb { get; init; }

    /// <summary>ISO 4217 currency code for the order total.</summary>
    /// <example>ETB</example>
    public required string Currency { get; init; }

    /// <summary>Current order state, serialized as a string enum.</summary>
    /// <example>Placed</example>
    public required OrderStatus Status { get; init; }

    /// <summary>UTC time when the order was accepted.</summary>
    /// <example>2026-11-30T15:00:00+00:00</example>
    public required DateTimeOffset CreatedAt { get; init; }
}
