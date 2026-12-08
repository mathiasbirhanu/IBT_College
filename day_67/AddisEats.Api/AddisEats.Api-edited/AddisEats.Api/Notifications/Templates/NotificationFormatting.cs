using System.Globalization;

namespace AddisEats.Api.Notifications.Templates;

/// <summary>
/// Shared formatting for notification content. All money renders as ETB with
/// invariant digits; all times render in Ethiopia Standard Time (EAT, UTC+3),
/// which observes no daylight saving.
/// </summary>
public static class NotificationFormatting
{
    private const string CurrencyCode = "ETB";

    private static readonly TimeZoneInfo AddisTimeZone = ResolveAddisTimeZone();

    public static string FormatEtb(decimal amountEtb) =>
        string.Create(CultureInfo.InvariantCulture, $"{CurrencyCode} {amountEtb:N2}");

    public static string FormatAddis(DateTimeOffset utcTime) =>
        TimeZoneInfo.ConvertTime(utcTime, AddisTimeZone)
            .ToString("dd MMM yyyy, HH:mm", CultureInfo.InvariantCulture) + " EAT";

    private static TimeZoneInfo ResolveAddisTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa");
        }
        catch (TimeZoneNotFoundException)
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById("E. Africa Standard Time");
            }
            catch (TimeZoneNotFoundException)
            {
                return TimeZoneInfo.CreateCustomTimeZone(
                    "AddisEats-EAT",
                    TimeSpan.FromHours(3),
                    "East Africa Time",
                    "EAT");
            }
        }
        catch (InvalidTimeZoneException)
        {
            return TimeZoneInfo.CreateCustomTimeZone(
                "AddisEats-EAT",
                TimeSpan.FromHours(3),
                "East Africa Time",
                "EAT");
        }
    }
}
