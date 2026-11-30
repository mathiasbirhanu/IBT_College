using System.ComponentModel.DataAnnotations;

namespace AddisEats.Api.Models;

/// <summary>Assigns a courier account to an order.</summary>
public sealed record AssignCourierRequest
{
    /// <summary>Opaque user identifier for a provisioned Courier account.</summary>
    /// <example>fc28b0cf-03f1-46c5-889f-13d1a614ca58</example>
    [Required]
    public Guid CourierUserId { get; init; }
}
