using System.ComponentModel.DataAnnotations;

namespace AddisEats.Api.Models;

/// <summary>Changes the lifecycle status of an order.</summary>
public sealed record UpdateOrderStatusRequest
{
    /// <summary>Replacement status as a string enum value, for example Preparing or Cancelled.</summary>
    /// <example>Preparing</example>
    [Required(ErrorMessage = "Status is required.")]
    public OrderStatus? Status { get; init; }
}
