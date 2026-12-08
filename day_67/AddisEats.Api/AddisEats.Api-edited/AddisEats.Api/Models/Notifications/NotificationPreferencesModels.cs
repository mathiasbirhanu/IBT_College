using System.ComponentModel.DataAnnotations;

namespace AddisEats.Api.Models.Notifications;

/// <summary>Current notification preferences for the authenticated account.</summary>
public sealed record NotificationPreferencesResponse
{
    /// <summary>Whether the account opted in to promotional email.</summary>
    public bool PromotionalEmailOptIn { get; init; }

    /// <summary>Always true: transactional notifications are exempt from preferences and always delivered.</summary>
    public bool TransactionalNotificationsExempt { get; init; } = true;
}

/// <summary>Updated notification preferences for the authenticated account.</summary>
public sealed record UpdateNotificationPreferencesRequest
{
    /// <summary>Opt in or out of promotional email. Transactional notifications are unaffected.</summary>
    [Required]
    public required bool PromotionalEmailOptIn { get; init; }
}
