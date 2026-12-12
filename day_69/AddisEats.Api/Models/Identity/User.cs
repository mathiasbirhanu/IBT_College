namespace AddisEats.Api.Models.Identity;

public enum UserRole
{
    Customer,
    Restaurant,
    Courier
}

public sealed class User
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public required string PhoneNumber { get; init; }

    /// <summary>
    /// Optional notification address. Stored only to deliver account notifications;
    /// never returned by API responses or written to logs. Provisioned development
    /// accounts receive their address from User Secrets, never from source control.
    /// </summary>
    public string? Email { get; init; }

    public required string PasswordHash { get; set; }

    public required UserRole Role { get; init; }

    public int? RestaurantId { get; init; }
}

public sealed class RefreshTokenRecord
{
    public required string TokenHash { get; init; }

    public required Guid UserId { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }

    public DateTimeOffset? RevokedAt { get; set; }

    public string? ReplacedByTokenHash { get; set; }
}
