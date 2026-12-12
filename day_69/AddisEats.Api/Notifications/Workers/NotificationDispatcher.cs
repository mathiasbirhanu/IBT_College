using AddisEats.Api.Jobs;
using AddisEats.Api.Notifications.Outbox;
using Microsoft.Extensions.Options;

namespace AddisEats.Api.Notifications.Workers;

/// <summary>
/// Feeds the bounded job queue from the outbox. Each cycle claims due
/// messages (Pending → Queued, so exactly one send job can exist per message)
/// and enqueues one work item per claim. Delivery itself happens in the
/// <see cref="AddisEats.Api.Jobs.NotificationWorker"/>, never here: a slow
/// provider can at most fill the bounded queue and apply backpressure to
/// deferred work, never stall a request or block other notifications beyond
/// the queue capacity.
/// </summary>
public sealed class NotificationDispatcher : BackgroundService
{
    private readonly IOutboxStore _outboxStore;
    private readonly IBackgroundJobQueue _jobQueue;
    private readonly NotificationOptions _options;
    private readonly ILogger<NotificationDispatcher> _logger;

    public NotificationDispatcher(
        IOutboxStore outboxStore,
        IBackgroundJobQueue jobQueue,
        IOptions<NotificationOptions> options,
        ILogger<NotificationDispatcher> logger)
    {
        _outboxStore = outboxStore;
        _jobQueue = jobQueue;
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
                    if (!_outboxStore.TryClaim(message))
                    {
                        continue;
                    }

                    await _jobQueue.EnqueueAsync(
                        JobWorkItem.ForOutboxNotification(message),
                        stoppingToken);
                    _logger.LogDebug(
                        "Queued delivery job for {EventName} via {Channel} (queue backlog {Backlog})",
                        message.EventName,
                        message.Channel,
                        _jobQueue.Backlog);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    "Outbox dispatch cycle failed with {ExceptionType}; continuing",
                    exception.GetType().Name);
                await Task.Delay(pollDelay, stoppingToken);
            }
        }
    }
}
