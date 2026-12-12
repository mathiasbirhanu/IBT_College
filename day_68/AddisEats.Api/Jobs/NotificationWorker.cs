using AddisEats.Api.Notifications;
using AddisEats.Api.Notifications.Channels;
using AddisEats.Api.Notifications.Outbox;
using Microsoft.Extensions.Options;

namespace AddisEats.Api.Jobs;

/// <summary>
/// Consumes the bounded job queue and delivers one notification per job.
///
/// Constructor dependencies are singletons only (queue, outbox, dead-letter
/// store, options, logger). Everything scoped — the channel registry and the
/// email/SMS channel and sender graph — is resolved inside a fresh DI scope
/// created per job with <see cref="IServiceScopeFactory"/>, so no scoped
/// service is ever captured by this long-lived worker and one job's graph is
/// disposed before the next job starts. The worker's stopping token is passed
/// to every await: queue reads, channel sends, and delays.
/// </summary>
public sealed class NotificationWorker : BackgroundService
{
    private readonly IBackgroundJobQueue _jobQueue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOutboxStore _outboxStore;
    private readonly IDeadLetterStore _deadLetterStore;
    private readonly NotificationOptions _options;
    private readonly ILogger<NotificationWorker> _logger;

    public NotificationWorker(
        IBackgroundJobQueue jobQueue,
        IServiceScopeFactory scopeFactory,
        IOutboxStore outboxStore,
        IDeadLetterStore deadLetterStore,
        IOptions<NotificationOptions> options,
        ILogger<NotificationWorker> logger)
    {
        _jobQueue = jobQueue;
        _scopeFactory = scopeFactory;
        _outboxStore = outboxStore;
        _deadLetterStore = deadLetterStore;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "Notification worker started (bounded queue, backlog {Backlog})",
            _jobQueue.Backlog);
        try
        {
            await foreach (var job in _jobQueue.Reader.ReadAllAsync(stoppingToken))
            {
                await ProcessJobAsync(job, stoppingToken);
                _jobQueue.IncrementProcessed();
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Graceful shutdown: the process owns the queue contents, so any
            // unprocessed jobs disappear with it; claimed-but-unsent outbox
            // messages were already released back to Pending by ProcessJobAsync.
        }

        _logger.LogInformation(
            "Notification worker stopped (processed {Processed} of {Enqueued} enqueued jobs)",
            _jobQueue.TotalProcessed,
            _jobQueue.TotalEnqueued);
    }

    private async Task ProcessJobAsync(JobWorkItem job, CancellationToken stoppingToken)
    {
        try
        {
            // One scope per job: scoped services resolve here and are disposed
            // with the scope before the next iteration begins.
            using IServiceScope scope = _scopeFactory.CreateScope();
            var registry = scope.ServiceProvider.GetRequiredService<NotificationChannelRegistry>();
            var channel = registry.Resolve(job.Message.Channel);
            var outcome = await channel.SendAsync(job.Message, stoppingToken);
            if (outcome.Success)
            {
                _outboxStore.MarkSent(job.Message, DateTimeOffset.UtcNow);
                _logger.LogInformation(
                    "Job {JobName} delivered on attempt {AttemptCount} (IdempotencyKey: {IdempotencyKey})",
                    job.JobName,
                    job.Message.AttemptCount + 1,
                    job.Message.IdempotencyKey);
                return;
            }

            HandleFailure(job, outcome.Error ?? "send failed");
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutdown interrupted the send: release the claim so the message
            // returns to Pending and is dispatched again on the next start.
            _outboxStore.MarkRetry(job.Message, DateTimeOffset.UtcNow, "shutdown during send");
            _logger.LogWarning(
                "Job {JobName} cancelled by shutdown; message returned to the outbox (IdempotencyKey: {IdempotencyKey})",
                job.JobName,
                job.Message.IdempotencyKey);
        }
        catch (Exception exception)
        {
            HandleFailure(job, $"channel failure ({exception.GetType().Name})");
        }
    }

    private void HandleFailure(JobWorkItem job, string error)
    {
        var message = job.Message;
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
                "Job {JobName} dead-lettered after {AttemptCount} attempts (IdempotencyKey: {IdempotencyKey})",
                job.JobName,
                message.AttemptCount,
                message.IdempotencyKey);
            return;
        }

        var delaySeconds = Math.Max(1, _options.RetryBaseDelaySeconds) * (int)Math.Pow(2, message.AttemptCount - 1);
        _outboxStore.MarkRetry(message, nowUtc.AddSeconds(delaySeconds), error);
        _logger.LogWarning(
            "Job {JobName} send failed; attempt {AttemptCount} of {MaxAttempts} scheduled with backoff (IdempotencyKey: {IdempotencyKey})",
            job.JobName,
            message.AttemptCount,
            Math.Max(1, _options.MaxAttempts),
            message.IdempotencyKey);
    }
}
