namespace AddisEats.Api.Jobs;

/// <summary>
/// Configuration for the Week 14 background job system. Defaults keep the
/// bounded job queue, the orphan sweep, and the daily digest enabled; every
/// value can be overridden through the <c>Jobs</c> configuration section.
/// </summary>
public sealed class JobSystemOptions
{
    /// <summary>
    /// Maximum number of job work items the bounded channel may hold. When the
    /// queue is full, publishers await capacity (backpressure) instead of
    /// dropping work; requests never publish, so a full queue can never stall
    /// an API caller.
    /// </summary>
    public int QueueCapacity { get; set; } = 128;

    /// <summary>Enables the scheduled orphaned-file sweeper.</summary>
    public bool OrphanSweepEnabled { get; set; } = true;

    /// <summary>Delay after startup before the first orphan sweep runs.</summary>
    public int OrphanSweepInitialDelayMinutes { get; set; } = 2;

    /// <summary>Interval between orphan sweeps.</summary>
    public int OrphanSweepIntervalMinutes { get; set; } = 60;

    /// <summary>
    /// Files on disk younger than this grace period are never deleted, even
    /// when unreferenced, so an upload whose reference write is still in
    /// flight is never swept.
    /// </summary>
    public int OrphanGracePeriodHours { get; set; } = 24;

    /// <summary>Enables the daily digest email job.</summary>
    public bool DailyDigestEnabled { get; set; } = true;

    /// <summary>Hour of day (Addis Ababa local time, EAT/UTC+3) the digest fires. Default keeps the 21:00 schedule.</summary>
    public int DailyDigestHourAddis { get; set; } = 21;

    /// <summary>Minute of the digest hour (Addis Ababa local time). Zero keeps the on-the-hour schedule.</summary>
    public int DailyDigestMinuteAddis { get; set; } = 0;

    /// <summary>How far back the digest looks for orders, in hours.</summary>
    public int DailyDigestWindowHours { get; set; } = 24;
}
