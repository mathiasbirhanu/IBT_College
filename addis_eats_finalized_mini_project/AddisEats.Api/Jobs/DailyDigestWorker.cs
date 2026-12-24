using AddisEats.Api.Models;
using AddisEats.Api.Models.Identity;
using AddisEats.Api.Notifications;
using AddisEats.Api.Notifications.Outbox;
using AddisEats.Api.Notifications.Templates;
using AddisEats.Api.Services.OrderServices;
using AddisEats.Api.Services.RestaurantServices;
using Microsoft.Extensions.Options;

namespace AddisEats.Api.Jobs;

/// <summary>
/// Scheduled job: composes and queues the daily order digest email for every
/// restaurant account with activity, at a fixed hour of the Addis Ababa day
/// (default 21:00 EAT). The wait between runs is a single token-aware
/// cancellation-aware delay, so shutdown interrupts the schedule immediately
/// and the process stops in seconds — never "waiting for the timer".
///
/// Constructor dependencies are singletons only; scoped services (order data,
/// account directory, renderer graph) are resolved inside a per-run scope
/// created with <see cref="IServiceScopeFactory"/>.
/// </summary>
public sealed class DailyDigestWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IBackgroundJobQueue _jobQueue;
    private readonly IOutboxStore _outboxStore;
    private readonly JobSystemOptions _options;
    private readonly ILogger<DailyDigestWorker> _logger;

    public DailyDigestWorker(
        IServiceScopeFactory scopeFactory,
        IBackgroundJobQueue jobQueue,
        IOutboxStore outboxStore,
        IOptions<JobSystemOptions> options,
        ILogger<DailyDigestWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _jobQueue = jobQueue;
        _outboxStore = outboxStore;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.DailyDigestEnabled)
        {
            _logger.LogInformation("Daily digest job disabled by configuration");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            var nextRunUtc = AddisClock.NextOccurrenceUtc(
                _options.DailyDigestHourAddis,
                _options.DailyDigestMinuteAddis);
            var delay = nextRunUtc - DateTimeOffset.UtcNow;
            _logger.LogInformation(
                "Daily digest scheduled for {NextRunAddis} (in {DelayTotalMinutes} min)",
                NotificationFormatting.FormatAddis(nextRunUtc),
                (int)Math.Ceiling(delay.TotalMinutes));
            try
            {
                if (delay > TimeSpan.Zero)
                {
                    await Task.Delay(delay, stoppingToken);
                }

                await EnqueueDigestJobsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    "Daily digest run failed with {ExceptionType}; rescheduling",
                    exception.GetType().Name);
                await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
            }
        }
    }

    private async Task EnqueueDigestJobsAsync(CancellationToken stoppingToken)
    {
        // One scope per run: every service this job touches resolves inside the
        // scope and is disposed with it.
        using IServiceScope scope = _scopeFactory.CreateScope();
        var orderService = scope.ServiceProvider.GetRequiredService<IOrderService>();
        var restaurantService = scope.ServiceProvider.GetRequiredService<IRestaurantService>();
        var directory = scope.ServiceProvider.GetRequiredService<IUserNotificationDirectory>();
        var composer = scope.ServiceProvider.GetRequiredService<DailyDigestComposer>();

        var nowUtc = DateTimeOffset.UtcNow;
        var windowStartUtc = nowUtc.AddHours(-Math.Max(1, _options.DailyDigestWindowHours));
        var queued = 0;

        var restaurants = restaurantService.GetAll(
            new RestaurantQuery { Limit = 50 },
            CancellationToken.None);
        foreach (var restaurant in restaurants.Items)
        {
            stoppingToken.ThrowIfCancellationRequested();
            var orders = orderService.GetOrdersForRestaurant(
                restaurant.Id,
                windowStartUtc,
                nowUtc,
                CancellationToken.None);
            if (orders.Count == 0)
            {
                continue;
            }

            var account = directory.GetContactByRestaurantId(restaurant.Id);
            if (account is null)
            {
                _logger.LogWarning(
                    "Daily digest skipped for restaurant {RestaurantId}: no restaurant account is provisioned",
                    restaurant.Id);
                continue;
            }

            var message = composer.Compose(
                new DailyDigestData(
                    restaurant.Id,
                    restaurant.Name,
                    windowStartUtc,
                    nowUtc,
                    orders),
                account.UserId,
                ResolveAddress(account),
                nowUtc);
            if (message is null)
            {
                continue;
            }

            if (_outboxStore.Contains(message.IdempotencyKey))
            {
                _logger.LogInformation(
                    "Daily digest for restaurant {RestaurantId} already queued today; skipped",
                    restaurant.Id);
                continue;
            }

            if (_outboxStore.TryEnqueue(message) && _outboxStore.TryClaim(message))
            {
                await _jobQueue.EnqueueAsync(
                    JobWorkItem.ForOutboxNotification(message),
                    stoppingToken);
                queued++;
            }
        }

        _logger.LogInformation(
            "Daily digest run queued {QueuedDigestCount} digest email(s) for the last {WindowHours} hour(s)",
            queued,
            Math.Max(1, _options.DailyDigestWindowHours));
    }

    // Same synthetic fallback rule as NotificationContentBuilder: accounts
    // without a registered address still receive inspectable development mail.
    private static string ResolveAddress(NotificationContact account) =>
        account.Email ?? $"{account.UserId:N}@dev.addiseats.invalid";
}
