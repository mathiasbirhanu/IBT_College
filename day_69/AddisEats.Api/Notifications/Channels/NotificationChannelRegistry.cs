using AddisEats.Api.Notifications.Outbox;

namespace AddisEats.Api.Notifications.Channels;

/// <summary>Resolves a channel by outbox channel value; all channels register at startup.</summary>
public sealed class NotificationChannelRegistry
{
    private readonly IReadOnlyDictionary<string, INotificationChannel> _channels;

    public NotificationChannelRegistry(IEnumerable<INotificationChannel> channels)
    {
        _channels = channels.ToDictionary(channel => channel.Name, StringComparer.Ordinal);
    }

    public INotificationChannel Resolve(NotificationChannel channel)
    {
        var name = channel.ToString();
        return _channels.TryGetValue(name, out var resolved)
            ? resolved
            : throw new InvalidOperationException($"No delivery channel is registered for '{name}'.");
    }
}
