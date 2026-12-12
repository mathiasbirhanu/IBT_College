using AddisEats.Api.Models.Identity;

namespace AddisEats.Api.Notifications;

/// <summary>
/// Notification-facing contact data resolved from the account store. Contains
/// delivery addresses only; never logged and never returned by API responses.
/// </summary>
public sealed record NotificationContact(
    Guid UserId,
    string? Email,
    string PhoneNumber,
    UserRole Role,
    int? RestaurantId);

/// <summary>
/// Read-only account directory used by the notification pipeline to resolve
/// recipients. Implemented by the authentication service over the in-memory
/// account store.
/// </summary>
public interface IUserNotificationDirectory
{
    NotificationContact? GetContact(Guid userId);

    NotificationContact? GetContactByRestaurantId(int restaurantId);

    IReadOnlyList<NotificationContact> GetContactsByRole(UserRole role);
}
