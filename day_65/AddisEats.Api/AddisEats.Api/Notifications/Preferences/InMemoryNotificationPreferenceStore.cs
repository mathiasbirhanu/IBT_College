using System.Collections.Concurrent;

namespace AddisEats.Api.Notifications.Preferences;

public sealed record NotificationPreference(
    Guid UserId,
    bool PromotionalEmailOptIn);

/// <summary>
/// Per-account notification preferences. Transactional notifications are
/// exempt from preferences and always delivered; only promotional messages
/// consult these flags.
/// </summary>
public interface INotificationPreferenceStore
{
    NotificationPreference Get(Guid userId);

    NotificationPreference Update(Guid userId, bool promotionalEmailOptIn);
}

public sealed class InMemoryNotificationPreferenceStore : INotificationPreferenceStore
{
    private readonly ConcurrentDictionary<Guid, NotificationPreference> _preferences = new();

    public NotificationPreference Get(Guid userId) =>
        _preferences.TryGetValue(userId, out var preference)
            ? preference
            : new NotificationPreference(userId, PromotionalEmailOptIn: false);

    public NotificationPreference Update(Guid userId, bool promotionalEmailOptIn)
    {
        var updated = new NotificationPreference(userId, promotionalEmailOptIn);
        _preferences[userId] = updated;
        return updated;
    }
}
