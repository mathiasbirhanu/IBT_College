using AddisEats.Api.Services.FileStorage;
using Microsoft.Extensions.Options;

namespace AddisEats.Api.Jobs;

/// <summary>
/// Scheduled job: sweeps the upload storage root for orphaned files — stored
/// images that no menu item or order references anymore and that are older
/// than the configured grace period. Deleting happens here, off the request
/// path, so an upload endpoint never pays for cleanup.
///
/// Constructor dependencies are singletons only; the scoped scanner (which
/// reads the menu/order stores and the file options) is resolved inside a
/// per-run scope created with <see cref="IServiceScopeFactory"/>. The tick
/// wait is <see cref="PeriodicTimer.WaitForNextTickAsync"/> with the stopping
/// token, so shutdown ends the schedule immediately.
/// </summary>
public sealed class OrphanedFileSweeper : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly JobSystemOptions _options;
    private readonly ILogger<OrphanedFileSweeper> _logger;

    public OrphanedFileSweeper(
        IServiceScopeFactory scopeFactory,
        IOptions<JobSystemOptions> options,
        ILogger<OrphanedFileSweeper> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.OrphanSweepEnabled)
        {
            _logger.LogInformation("Orphaned-file sweeper disabled by configuration");
            return;
        }

        var initialDelay = TimeSpan.FromMinutes(Math.Max(0, _options.OrphanSweepInitialDelayMinutes));
        try
        {
            if (initialDelay > TimeSpan.Zero)
            {
                await Task.Delay(initialDelay, stoppingToken);
            }

            await RunSweepAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return;
        }

        var interval = TimeSpan.FromMinutes(Math.Max(1, _options.OrphanSweepIntervalMinutes));
        using var timer = new PeriodicTimer(interval);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await RunSweepAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutdown: the timer is disposed and the host stops immediately.
        }
    }

    private async Task RunSweepAsync(CancellationToken stoppingToken)
    {
        try
        {
            // One scope per sweep run; the scanner and everything it resolves
            // are disposed with the scope when the run completes.
            using IServiceScope scope = _scopeFactory.CreateScope();
            var scanner = scope.ServiceProvider.GetRequiredService<IOrphanedFileScanner>();
            var gracePeriod = TimeSpan.FromHours(Math.Max(1, _options.OrphanGracePeriodHours));
            var result = await Task.Run(() => scanner.Sweep(gracePeriod, stoppingToken), stoppingToken);
            _logger.LogInformation(
                "Orphan sweep finished: scanned {ScannedFileCount} file(s), deleted {DeletedFileCount} orphan(s), kept {KeptFileCount}, errors {ErrorCount}",
                result.Scanned,
                result.Deleted,
                result.Kept,
                result.Errors);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(
                "Orphan sweep failed with {ExceptionType}; the next scheduled sweep will retry",
                exception.GetType().Name);
        }
    }
}
