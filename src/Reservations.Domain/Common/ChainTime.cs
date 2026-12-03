namespace Reservations.Domain.Common;

/// <summary>
/// The chain's single time zone (Europe/Kyiv). Reservation times are stored as Kyiv local
/// wall-clock values (<see cref="DateTimeKind.Unspecified"/>), and "now" is always derived from
/// an injected <see cref="TimeProvider"/> so tests can control the clock.
/// </summary>
public static class ChainTime
{
    public const string TimeZoneId = "Europe/Kyiv";

    /// <summary>The Europe/Kyiv zone (falls back to older or Windows ids where the IANA name is unknown).</summary>
    public static TimeZoneInfo Zone { get; } = FindZone();

    /// <summary>The current Kyiv local time according to <paramref name="clock"/>.</summary>
    public static DateTime Now(TimeProvider clock) =>
        TimeZoneInfo.ConvertTimeFromUtc(clock.GetUtcNow().UtcDateTime, Zone);

    /// <summary>
    /// Normalizes a timestamp to Kyiv local wall-clock time with <see cref="DateTimeKind.Unspecified"/>.
    /// Unspecified values are taken as already being Kyiv local time; UTC or machine-local values are converted.
    /// </summary>
    public static DateTime ToLocal(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => TimeZoneInfo.ConvertTimeFromUtc(value, Zone),
        DateTimeKind.Local => TimeZoneInfo.ConvertTime(value, Zone),
        _ => value,
    };

    private static TimeZoneInfo FindZone()
    {
        foreach (var id in new[] { TimeZoneId, "Europe/Kiev", "FLE Standard Time" })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException)
            {
                // Try the next id.
            }
        }
        throw new InvalidOperationException($"Time zone '{TimeZoneId}' is not available on this system.");
    }
}
