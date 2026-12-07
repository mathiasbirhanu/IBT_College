using AddisEats.Api.Notifications.Channels;
using AddisEats.Api.Notifications.Outbox;
using Microsoft.Extensions.Options;

namespace AddisEats.Api.Notifications.Workers;

/// <summary>
/// Drains the outbox independently of any request. Each message is sent at
/// most once per attempt cycle: failures back off exponentially
/// (Base * 2^(attempt-1)), are retried up to MaxAttempts total, and are then
/// moved to the dead-letter store. The idempotency key is never re-enqueued,
/// so a retried send produces exactly one message.
/// </summary>
public sealed class NotificationDispatcher : BackgroundService
{
    private readonly IOutboxStore _outboxStore;
    private readonly IDeadLetterStore _deadLetterStore;
    private readonly NotificationChannelRegistry _channelRegistry;
    private readonly NotificationOptions _options;
    private readonly ILogger<NotificationDispatcher> _logger;

    public NotificationDispatcher(
        IOutboxStore outboxStore,
        IDeadLetterStore deadLetterStore,
        NotificationChannelRegistry channelRegistry,
        IOptions<NotificationOptions> options,
        ILogger<NotificationDispatcher> logger)
    {
        _outboxStore = outboxStore;
        _deadLetterStore = deadLetterStore;
        _channelRegistry = channelRegistry;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var pollDelay = TimeSpan.FromMilliseconds(
            Math.Max(100, _options.DispatcherPollDelayMilliseconds));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var due = _outboxStore.GetDue(DateTimeOffset.UtcNow, 20);
                if (due.Count == 0)
                {
                    await Task.Delay(pollDelay, stoppingToken);
                    continue;
                }

                foreach (var message in due)
                {
                    await SendOneAsync(message, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    "Notification dispatcher cycle failed with {ExceptionType}; continuing",
                    exception.GetType().Name);
                await Task.Delay(pollDelay, stoppingToken);
            }
        }
    }

    private async Task SendOneAsync(OutboxMessage message, CancellationToken stoppingToken)
    {
        try
        {
            var channel = _channelRegistry.Resolve(message.Channel);
            var outcome = await channel.SendAsync(message, stoppingToken);
            if (outcome.Success)
            {
                _outboxStore.MarkSent(message, DateTimeOffset.UtcNow);
                _logger.LogInformation(
                    "Notification {EventName} sent via {Channel} on attempt {AttemptCount} (IdempotencyKey: {IdempotencyKey})",
                    message.EventName,
                    message.Channel,
                    message.AttemptCount + 1,
                    message.IdempotencyKey);
                return;
            }

            HandleFailure(message, outcome.Error ?? "send failed");
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            HandleFailure(message, $"channel failure ({exception.GetType().Name})");
        }
    }

    private void HandleFailure(OutboxMessage message, string error)
    {
        message.AttemptCount++;
        var nowUtc = DateTimeOffset.UtcNow;
        if (message.AttemptCount >= Math.Max(1, _options.MaxAttempts))
        {
            _outboxStore.MarkDeadLettered(message, nowUtc, error);
            _deadLetterStore.Add(
                new DeadLetterRecord(
                    message.IdempotencyKey,
                    message.EventName,
                    message.Channel,
                    message.Category,
                    message.RecipientUserId,
                    message.RecipientAddress,
                    message.Subject,
                    message.AttemptCount,
                    message.CreatedAtUtc,
                    nowUtc,
                    error),
                message);
            _logger.LogWarning(
                "Notification {EventName} dead-lettered after {AttemptCount} attempts (IdempotencyKey: {IdempotencyKey})",
                message.EventName,
                message.AttemptCount,
                message.IdempotencyKey);
            return;
        }

        var delaySeconds = Math.Max(1, _options.RetryBaseDelaySeconds) * (int)Math.Pow(2, message.AttemptCount - 1);
        _outboxStore.MarkRetry(message, nowUtc.AddSeconds(delaySeconds), error);
        _logger.LogWarning(
            "Notification {EventName} send failed; attempt {AttemptCount} of {MaxAttempts} scheduled with backoff (IdempotencyKey: {IdempotencyKey})",
            message.EventName,
            message.AttemptCount,
            Math.Max(1, _options.MaxAttempts),
            message.IdempotencyKey);
    }
}
