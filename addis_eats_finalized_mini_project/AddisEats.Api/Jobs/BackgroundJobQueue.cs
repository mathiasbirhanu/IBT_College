using System.Threading.Channels;
using Microsoft.Extensions.Options;

namespace AddisEats.Api.Jobs;

/// <summary>
/// Write side of the bounded background job queue. Publishers await capacity
/// when the queue is full — bounded, with backpressure, never dropping work.
/// </summary>
public interface IBackgroundJobQueue
{
    ChannelReader<JobWorkItem> Reader { get; }

    /// <summary>Enqueues one work item; waits while the queue is at capacity.</summary>
    ValueTask EnqueueAsync(JobWorkItem job, CancellationToken cancellationToken);

    /// <summary>Current backlog (items waiting to be processed).</summary>
    int Backlog { get; }

    /// <summary>Total items accepted since startup (Interlocked counter).</summary>
    long TotalEnqueued { get; }

    /// <summary>Total items processed since startup (Interlocked counter).</summary>
    long TotalProcessed { get; }

    /// <summary>Called by the consumer after a job completes.</summary>
    void IncrementProcessed();
}

/// <summary>
/// Process-wide job queue implemented as a single bounded
/// <see cref="Channel{T}"/> registered as a singleton. The channel is the only
/// "mutable" state here and is itself thread-safe; the two totals are plain
/// longs maintained with <see cref="Interlocked"/> so no lock is needed. All
/// publishers are background workers (the outbox dispatcher, the daily digest
/// worker), so awaiting capacity applies backpressure to deferred work only —
/// never to an HTTP request.
/// </summary>
public sealed class BackgroundJobQueue : IBackgroundJobQueue
{
    private readonly Channel<JobWorkItem> _channel;
    private long _totalEnqueued;
    private long _totalProcessed;

    public BackgroundJobQueue(IOptions<JobSystemOptions> options)
    {
        var capacity = Math.Max(1, options.Value.QueueCapacity);
        _channel = Channel.CreateBounded<JobWorkItem>(new BoundedChannelOptions(capacity)
        {
            // Bounded + Wait: a full queue makes publishers wait instead of
            // dropping notifications or growing memory without limit.
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            AllowSynchronousContinuations = false
        });
    }

    public ChannelReader<JobWorkItem> Reader => _channel.Reader;

    public int Backlog => _channel.Reader.Count;

    public long TotalEnqueued => Interlocked.Read(ref _totalEnqueued);

    public long TotalProcessed => Interlocked.Read(ref _totalProcessed);

    public async ValueTask EnqueueAsync(JobWorkItem job, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        await _channel.Writer.WriteAsync(job, cancellationToken);
        Interlocked.Increment(ref _totalEnqueued);
    }

    public void IncrementProcessed() => Interlocked.Increment(ref _totalProcessed);
}
