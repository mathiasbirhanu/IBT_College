using AddisEats.Api.Notifications.Events;
using AddisEats.Api.Notifications.Outbox;
using AddisEats.Api.Notifications.Preferences;
using AddisEats.Api.Notifications.Templates;
using Microsoft.Extensions.Options;

namespace AddisEats.Api.Notifications.Workers;

/// <summary>
/// Consumes domain events raised by services and applies the notification
/// matrix, writing fully rendered notifications to the outbox. Runs outside
/// the request path so no caller ever waits for notification work.
/// </summary>
public sealed class DomainEventWorker : BackgroundService
{
    private readonly IDomainEventSubscription _subscription;
    private readonly NotificationContentBuilder _contentBuilder;
    private readonly IOutboxStore _outboxStore;
    private readonly IDeadLetterStore _deadLetterStore;
    private readonly INotificationPreferenceStore _preferenceStore;
    private readonly NotificationOptions _options;
    private readonly ILogger<DomainEventWorker> _logger;

    public DomainEventWorker(
        InMemoryDomainEventQueue eventQueue,
        NotificationContentBuilder contentBuilder,
        IOutboxStore outboxStore,
        IDeadLetterStore deadLetterStore,
        INotificationPreferenceStore preferenceStore,
        IOptions<NotificationOptions> options,
        ILogger<DomainEventWorker> logger)
    {
        _subscription = eventQueue.Subscribe();
        _contentBuilder = contentBuilder;
        _outboxStore = outboxStore;
        _deadLetterStore = deadLetterStore;
        _preferenceStore = preferenceStore;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var pollDelay = TimeSpan.FromMilliseconds(
            Math.Max(20, _options.EventWorkerPollDelayMilliseconds));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (_subscription.TryDequeue(out var domainEvent) && domainEvent is not null)
                {
                    HandleEvent(domainEvent);
                    continue;
                }

                await Task.Delay(pollDelay, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    "Notification event worker failed with {ExceptionType}; continuing (CorrelationId: background)",
                    exception.GetType().Name);
                await Task.Delay(pollDelay, stoppingToken);
            }
        }
    }

    private void HandleEvent(object domainEvent)
    {
        var nowUtc = DateTimeOffset.UtcNow;
        var drafts = _contentBuilder.BuildDrafts(domainEvent, nowUtc);
        var queued = 0;
        var suppressed = 0;
        foreach (var draft in drafts)
        {
            if (draft.Category == NotificationCategory.Promotional &&
                !_preferenceStore.Get(draft.RecipientUserId).PromotionalEmailOptIn)
            {
                suppressed++;
                continue;
            }

            if (_outboxStore.Contains(draft.IdempotencyKey) ||
                _deadLetterStore.Contains(draft.IdempotencyKey))
            {
                continue;
            }

            var message = new OutboxMessage
            {
                Id = Guid.NewGuid(),
                IdempotencyKey = draft.IdempotencyKey,
                EventName = draft.EventName,
                Channel = draft.Channel,
                Category = draft.Category,
                RecipientUserId = draft.RecipientUserId,
                RecipientAddress = draft.RecipientAddress,
                Subject = draft.Subject,
                HtmlBody = draft.HtmlBody,
                TextBody = draft.TextBody,
                CreatedAtUtc = nowUtc,
                AttemptCount = 0,
                NextAttemptAtUtc = nowUtc
            };
            if (_outboxStore.TryEnqueue(message))
            {
                queued++;
            }
        }

        if (queued > 0)
        {
            _logger.LogInformation(
                "Queued {QueuedNotificationCount} notification(s) for event {EventName}",
                queued,
                EventNameOf(domainEvent));
        }

        if (suppressed > 0)
        {
            _logger.LogDebug(
                "Suppressed {SuppressedNotificationCount} promotional notification(s) by preferences for event {EventName}",
                suppressed,
                EventNameOf(domainEvent));
        }
    }

    private static string EventNameOf(object domainEvent) => domainEvent switch
    {
        OrderPlacedEvent => "order.placed",
        CourierAssignedEvent => "courier.assigned",
        DeliveryConfirmedEvent => "delivery.confirmed",
        MenuItemUpdatedEvent => "menu.updated",
        _ => "unknown.event"
    };
}
