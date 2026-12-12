using AddisEats.Api.Notifications.Templates;

namespace AddisEats.Api.Jobs;

/// <summary>
/// Addis Ababa wall-clock helpers for scheduled jobs. All schedules resolve
/// against Ethiopia Standard Time (EAT, UTC+3), which observes no daylight
/// saving, so a fixed hour stays a fixed local hour all year.
/// </summary>
public static class AddisClock
{
    /// <summary>Ethiopia Standard Time shared with notification formatting.</summary>
    public static TimeZoneInfo Zone => NotificationFormatting.AddisTimeZone;

    /// <summary>Current wall-clock time in Addis Ababa.</summary>
    public static DateTimeOffset NowAddis => TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Zone);

    /// <summary>
    /// The next UTC instant at which the Addis Ababa wall clock shows the
    /// given hour and minute. Always strictly in the future: when the time
    /// matches "now", the following day is returned.
    /// </summary>
    public static DateTimeOffset NextOccurrenceUtc(int hour, int minute = 0)
    {
        var nowUtc = DateTimeOffset.UtcNow;
        var nowAddis = TimeZoneInfo.ConvertTime(nowUtc, Zone);
        var candidate = new DateTimeOffset(
            nowAddis.Year,
            nowAddis.Month,
            nowAddis.Day,
            hour,
            minute,
            0,
            Zone.BaseUtcOffset);
        if (candidate <= nowAddis)
        {
            candidate = candidate.AddDays(1);
        }

        // EAT has no daylight saving, so the zone's base offset converts losslessly.
        return candidate.ToUniversalTime();
    }
}
