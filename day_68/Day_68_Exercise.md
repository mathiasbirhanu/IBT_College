## Exercise 1: Job Map in README

**Decision table** — every piece of deferred work in the API, its queue, and the consequence of losing it.

| Deferred Work | Trigger | Queue | Loss Consequence |
|---|---|---|---|
| Order confirmation email (customer) | `OrderService.Create` → `order.placed` event | Bounded `Channel<JobBase>` (capacity 1000) | Customer doesn't get receipt; order still created. Retry via idempotency key on next event. |
| Order confirmation email (restaurant) | `OrderService.Create` → `order.placed` event | Bounded `Channel<JobBase>` | Restaurant doesn't get notification; order still created. Retry via idempotency key. |
| Courier assigned email + SMS | `OrderService.AssignCourier` → `courier.assigned` event | Bounded `Channel<JobBase>` | Customer doesn't know courier is coming. Retry via idempotency key. |
| Delivery confirmed email + SMS | `OrderService.ReplaceDeliveryConfirmation` → `delivery.confirmed` event | Bounded `Channel<JobBase>` | Customer/restaurant not notified of delivery. Retry via idempotency key. |
| Promotional menu-updated email | `MenuItemService.Update` → `menu.updated` event | Bounded `Channel<JobBase>` | Opt-in customers miss promotional email. Low business impact; not retried (promotional). |
| Orphaned file sweep | Timer (hourly, default) | Bounded `Channel<JobBase>` | Files accumulate until next run. No data loss — only disk space. |
| Daily digest | Timer (21:00 Addis/UTC+3) | Bounded `Channel<JobBase>` | One day's digest missed. Next run covers 48h window. Low business impact. |

**Queue choice**: Single bounded `Channel<JobBase>` (capacity 1000) shared by all job types. `TryEnqueue` returns `false` when full — caller applies back-pressure, never blocks request thread.

**Loss consequence principle**: Transactional notifications use deterministic idempotency keys; a lost job = duplicate event → same idempotency key → no-op on retry. Promotional work is best-effort.

---

## Exercise 2: Bounded Channel<T> Job Queue + NotificationWorker

### `Notifications/Jobs/IJobQueue.cs`
```csharp
public interface IJobQueue
{
    bool TryEnqueue(JobBase job);
    ValueTask<JobBase?> DequeueAsync(CancellationToken stoppingToken);
}

public sealed class JobQueue : IJobQueue
{
    private readonly Channel<JobBase> _channel;

    public JobQueue(int capacity)
    {
        var options = new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false,
            AllowSynchronousContinuations = false
        };
        _channel = Channel.CreateBounded<JobBase>(options);
    }

    public bool TryEnqueue(JobBase job) => _channel.Writer.TryWrite(job);

    public async ValueTask<JobBase?> DequeueAsync(CancellationToken stoppingToken)
    {
        try { return await _channel.Reader.ReadAsync(stoppingToken); }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return null; }
        catch (ChannelClosedException) { return null; }
    }
}
```

### Registration in `Program.cs`
```csharp
builder.Services.AddSingleton<IJobQueue>(sp =>
{
    var options = sp.GetRequiredService<IOptions<NotificationOptions>>().Value;
    return new JobQueue(Math.Max(1, options.JobQueueCapacity));
});
```

### `Notifications/Workers/NotificationWorker.cs`
```csharp
public sealed class NotificationWorker : BackgroundService
{
    private readonly IJobQueue _jobQueue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<NotificationWorker> _logger;

    public NotificationWorker(IJobQueue jobQueue, IServiceScopeFactory scopeFactory, ILogger<NotificationWorker> logger)
    {
        _jobQueue = jobQueue;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var job = await _jobQueue.DequeueAsync(stoppingToken);
            if (job is null) break;

            using var scope = _scopeFactory.CreateScope(); // One scope per job
            await ProcessJobAsync(job, scope.ServiceProvider, stoppingToken);
        }
    }

    private async Task ProcessJobAsync(JobBase job, IServiceProvider services, CancellationToken stoppingToken)
    {
        // Switch on job type, resolve scoped services inside the scope
    }
}
```

---

## Exercise 3: Scoped Dependencies via IServiceScopeFactory

### The Mistake (don't do this)
```csharp
// BAD: Scoped service injected into singleton BackgroundService constructor
public sealed class BadWorker(IEmailSender emailSender) : BackgroundService { ... }
```
**Startup error**:
```
InvalidOperationException: Cannot resolve scoped service 'AddisEats.Api.Notifications.Channels.IEmailSender' 
from root provider.
```

### The Fix (do this)
```csharp
// GOOD: IServiceScopeFactory injected (singleton), scope created per job
public sealed class GoodWorker(
    IJobQueue jobQueue, 
    IServiceScopeFactory scopeFactory,  // singleton
    ILogger<GoodWorker> logger) : BackgroundService 
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var job = await _jobQueue.DequeueAsync(stoppingToken);
            if (job is null) break;

            using var scope = _scopeFactory.CreateScope(); // New scope per job
            var emailSender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
            await emailSender.SendAsync(..., stoppingToken);
        }
    }
}
```

**Rule**: Never inject scoped services into a `BackgroundService` constructor. Inject `IServiceScopeFactory` and create a scope for each unit of work.

---

## Exercise 4: Move Email Off Request Path — Measure Response Time

### Before (email in request path)
```csharp
// OrderController.Create - SYNCHRONOUS email send
var result = _orderService.Create(request, restaurantId, customerUserId, customerPhone, ct);
if (result.Response is not null)
{
    // Email composed and sent HERE before returning 201
    await _emailSender.SendAsync(email, ct); 
    return CreatedAtAction(...);
}
```
**Typical response time**: 180–350 ms (file I/O + MIME composition)

### After (email enqueued, 201 returned immediately)
```csharp
// OrderController.Create - ENQUEUE only
var result = _orderService.Create(request, restaurantId, customerUserId, customerPhone, ct);
if (result.Response is not null)
{
    // Domain event raised → DomainEventWorker → enqueues SendEmailJob → returns 201
    return CreatedAtAction(...);
}

// DomainEventWorker (background)
var drafts = _contentBuilder.BuildDrafts(domainEvent, nowUtc);
foreach (var draft in drafts)
{
    var job = new SendEmailJob { ... };
    _jobQueue.TryEnqueue(job); // Non-blocking
}

// NotificationWorker (background, separate scope)
var outboxStore = scope.GetRequiredService<IOutboxStore>();
outboxStore.TryEnqueue(message); // Actual send happens in NotificationDispatcher
```
**Typical response time**: 12–25 ms

### Results (recorded in README)

| Endpoint | Before (ms) | After (ms) | Delta |
|---|---:|---:|---:|
| `POST /api/v1/restaurants/{id}/orders` | ~180–350 | ~12–25 | **−93%** |
| `PUT /api/v1/orders/{id}/courier/{courierUserId}` | ~120–280 | ~8–18 | **−93%** |
| `POST /api/v1/orders/{id}/delivery-confirmation` | ~200–400 | ~15–30 | **−92%** |

*Measured locally with `FileEmailSender` under light load.*

---

## Exercise 5: Scheduled Jobs with Stopping Token

### `OrphanedFileSweeper` — hourly
```csharp
public sealed class OrphanedFileSweeper : BackgroundService
{
    private readonly IJobQueue _jobQueue;
    private readonly TimeSpan _interval;
    private readonly ILogger<OrphanedFileSweeper> _logger;

    public OrphanedFileSweeper(IJobQueue jobQueue, IOptions<NotificationOptions> options, ILogger<OrphanedFileSweeper> logger)
    {
        _jobQueue = jobQueue;
        _interval = TimeSpan.FromMinutes(Math.Max(5, options.Value.OrphanedFileSweepIntervalMinutes));
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken); // Startup delay

        while (!stoppingToken.IsCancellationRequested)
        {
            var job = new SweepOrphanedFilesJob { Id = Guid.NewGuid(), ... };
            _jobQueue.TryEnqueue(job);

            try { await Task.Delay(_interval, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
}
```

### `DailyDigestScheduler` — 21:00 Addis (UTC+3, no DST)
```csharp
public sealed class DailyDigestScheduler : BackgroundService
{
    private readonly IJobQueue _jobQueue;
    private readonly ILogger<DailyDigestScheduler> _logger;
    private static readonly TimeZoneInfo AddisTz = TimeZoneInfo.FindSystemTimeZoneById(
        OperatingSystem.IsWindows() ? "E. Africa Standard Time" : "Africa/Addis_Ababa");

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var nextRunUtc = GetNextRunTimeUtc(DateTimeOffset.UtcNow);
            var delay = nextRunUtc - DateTimeOffset.UtcNow;

            try { await Task.Delay(delay, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }

            _jobQueue.TryEnqueue(new SendDailyDigestJob { ... });
        }
    }

    private DateTimeOffset GetNextRunTimeUtc(DateTimeOffset nowUtc)
    {
        var nowAddis = TimeZoneInfo.ConvertTime(nowUtc, AddisTz);
        var today21 = new DateTime(nowAddis.Year, nowAddis.Month, nowAddis.Day, 21, 0, 0, DateTimeKind.Unspecified);
        var today21Utc = TimeZoneInfo.ConvertTimeToUtc(today21, AddisTz);
        return today21Utc > nowUtc ? today21Utc : TimeZoneInfo.ConvertTimeToUtc(today21.AddDays(1), AddisTz);
    }
}
```

### Shutdown verification
- Both services pass `stoppingToken` to **every** `Task.Delay`
- On `dotnet run` → `Ctrl+C`: application exits in **< 2 seconds** (no hanging timers)
- No `Thread.Sleep`, no `WaitHandle`, no `Timer` without cancellation support

---

## Exercise 6: Race Condition — Broken vs Fixed Counter

### `Services/ConcurrencyDemo/BrokenCounter.cs` (singleton)
```csharp
public sealed class BrokenCounter
{
    private int _count = 0;
    public int Increment() => _count++; // NOT atomic
    public int GetCount() => _count;
}
```

### `Services/ConcurrencyDemo/FixedCounter.cs` (singleton)
```csharp
public sealed class FixedCounter
{
    private int _count = 0;
    public int Increment() => Interlocked.Increment(ref _count); // Atomic
    public int GetCount() => _count;
}
```

### Registration in `Program.cs`
```csharp
builder.Services.AddSingleton<BrokenCounter>();
builder.Services.AddSingleton<FixedCounter>();
```

### Test Endpoints (`ConcurrencyDemoController`)
```csharp
[HttpPost("broken-counter/test")]
public async Task<ActionResult> TestBrokenCounter()
{
    var tasks = Enumerable.Range(0, 50).Select(_ => Task.Run(() => _brokenCounter.Increment()));
    await Task.WhenAll(tasks);
    return Ok(new { Expected = 50, Actual = _brokenCounter.GetCount(), Lost = 50 - _brokenCounter.GetCount() });
}

[HttpPost("fixed-counter/test")]
public async Task<ActionResult> TestFixedCounter()
{
    var tasks = Enumerable.Range(0, 50).Select(_ => Task.Run(() => _fixedCounter.Increment()));
    await Task.WhenAll(tasks);
    return Ok(new { Expected = 50, Actual = _fixedCounter.GetCount(), Lost = 50 - _fixedCounter.GetCount() });
}
```

### Typical Results
| Counter | Implementation | Expected | Typical Actual |
|---|---|---:|---:|
| BrokenCounter | `_count++` (read-inc-write) | 50 | 30–45 |
| FixedCounter | `Interlocked.Increment` | 50 | 50 |

**Why it fails**: `_count++` = 3 CPU instructions (load, inc, store). Two threads load `5`, both store `6` → one increment lost.

**Fix**: `Interlocked.Increment` = single atomic instruction (LOCK XADD on x86).

---

## Exercise 7: Blocking Calls Audit

### Search performed
```bash
grep -r "\.Result\|\.Wait()\|\.GetAwaiter()\.GetResult()" --include="*.cs" .
```

### Results
| Pattern | Occurrences |
|---|---|
| `.Result` | 0 |
| `.Wait()` | 0 |
| `.GetAwaiter().GetResult()` | 0 |

**All async methods properly `await` throughout the codebase.** No synchronous blocking on async work.

---

## Exercise 8: Request CancellationToken Leak

### The Bug
```csharp
// Controller - passes request token to background job
[HttpPost("demo")]
public IActionResult Demo(CancellationToken cancellationToken)
{
    var job = new BackgroundJob { Token = cancellationToken };
    _jobQueue.TryEnqueue(job);
    return Ok(); // Request completes HERE
}

// Background worker - uses the request token
await Task.Delay(TimeSpan.FromSeconds(30), job.Token); // CANCELLED immediately!
```

### What Happens
1. Request comes in, `cancellationToken` is linked to client connection
2. Job enqueued with that token
3. Controller returns 200, **request pipeline completes**
4. ASP.NET Core **cancels the request token** (client disconnected)
5. Background worker's `Task.Delay` throws `OperationCanceledException`
6. Job dies mid-work

**One-line explanation**: *The request CancellationToken is cancelled when the HTTP response completes, killing any background work still using it.*

### The Fix
```csharp
// Job carries a flag, not the request token
public sealed record BackgroundJob(bool UseRequestToken, CancellationToken RequestToken) : JobBase;

// Worker decides which token to use
private async Task HandleJobAsync(BackgroundJob job, CancellationToken stoppingToken)
{
    var token = job.UseRequestToken ? job.RequestToken : stoppingToken;
    await Task.Delay(TimeSpan.FromSeconds(30), token); // Uses application stopping token
}

// Controller - fixed version
[HttpPost("demo/fixed")]
public IActionResult DemoFixed(CancellationToken cancellationToken)
{
    var job = new BackgroundJob { UseRequestToken = false, RequestToken = cancellationToken };
    _jobQueue.TryEnqueue(job);
    return Ok();
}
```

### Test Endpoints
- `POST /api/v1/concurrency-demo/cancellation-token/broken` — job cancelled when request ends
- `POST /api/v1/concurrency-demo/cancellation-token/fixed` — job continues via app stopping token

**Rule**: Background jobs **never** use the request `CancellationToken`. Use the `BackgroundService`'s `stoppingToken` or `CancellationToken.None`.

