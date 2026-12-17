using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Graph.Schedule;

namespace Aw.Sindri.Core.Digests;

/// <summary>
/// When the daily digest is due (issue 5255): one local time a day in one timezone, held while the quiet hours last. A due time that was missed is caught up once, whatever the number of days
/// missed. A delivery time a spring-forward skips is due at the first valid instant after it, and one a fall-back repeats is due at its first occurrence only, so each day has one
/// (<see cref="CronExpression"/> has both rules).
/// </summary>
public sealed class DigestSchedule
{
    /// <summary>The delivery time when the profile names none.</summary>
    public const string DefaultAt = "09:00";

    private readonly CronExpression _daily;
    private readonly TimeZoneInfo _zone;
    private readonly (TimeOnly Start, TimeOnly End)? _quiet;

    private DigestSchedule(CronExpression daily, TimeZoneInfo zone, string timezone, (TimeOnly Start, TimeOnly End)? quiet)
    {
        _daily = daily;
        _zone = zone;
        _quiet = quiet;
        Timezone = timezone;
    }

    /// <summary>The timezone the times are read in.</summary>
    public string Timezone { get; }

    /// <summary>Reads the profile's times.</summary>
    /// <param name="timezone">'digest.timezone', or null for <paramref name="machineZone"/>.</param>
    /// <param name="at">'digest.at', or null for <see cref="DefaultAt"/>.</param>
    /// <param name="quietHours">'digest.quietHours', or null for none.</param>
    /// <param name="machineZone">The machine's own timezone id.</param>
    /// <returns>The schedule, or SND-PROFILE-002 naming the key that does not read.</returns>
    public static Result<DigestSchedule> From(string? timezone, string? at, string? quietHours, string machineZone)
    {
        ArgumentNullException.ThrowIfNull(machineZone);
        var id = timezone ?? machineZone;
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone))
        {
            return Invalid("digest.timezone", $"'{id}' is not a known IANA id; use a name like America/Los_Angeles, or leave the key out for this machine's timezone");
        }

        if (!TryTime(at ?? DefaultAt, out var time))
        {
            return Invalid("digest.at", $"'{at}' is not a time; write it as HH:mm, such as 09:00");
        }

        (TimeOnly Start, TimeOnly End)? quiet = null;
        if (quietHours is not null)
        {
            if (!TrySpan(quietHours, out var span))
            {
                return Invalid("digest.quietHours", $"'{quietHours}' is not a span; write it as HH:mm-HH:mm with two different times, such as 22:00-07:00");
            }

            quiet = span;
        }

        return CronExpression.TryParse(string.Create(CultureInfo.InvariantCulture, $"{time.Minute} {time.Hour} * * *"), id, out var daily, out var error)
            ? new DigestSchedule(daily, zone, id, quiet)
            : Invalid("digest.timezone", error);
    }

    /// <summary>The machine's timezone as an IANA id, or UTC when it has none.</summary>
    /// <param name="clock">The clock, which knows the machine's timezone.</param>
    /// <returns>The id.</returns>
    public static string MachineZone(TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        return clock.LocalTimeZone.HasIanaId ? clock.LocalTimeZone.Id : TimeZoneInfo.Utc.Id;
    }

    /// <summary>The due time to deliver now.</summary>
    /// <param name="handled">The last due time that was delivered or had nothing to say.</param>
    /// <param name="now">The time now.</param>
    /// <returns>The newest due time after <paramref name="handled"/>, or null when none passed or the quiet hours hold it.</returns>
    public DateTimeOffset? Due(DateTimeOffset handled, DateTimeOffset now) => InQuietHours(now) ? null : _daily.LastTick(handled, now);

    /// <summary>The first due time after <paramref name="after"/>, before any quiet hours move its delivery.</summary>
    /// <param name="after">The instant to start after.</param>
    /// <returns>The due time.</returns>
    public DateTimeOffset Next(DateTimeOffset after) => _daily.Next(after);

    // why: TimeOnly.IsBetween includes the start, leaves out the end and reads a start after the end as a span over midnight
    private bool InQuietHours(DateTimeOffset now) =>
        _quiet is { } quiet && TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, _zone).DateTime).IsBetween(quiet.Start, quiet.End);

    private static bool TryTime(string text, out TimeOnly time) => TimeOnly.TryParseExact(text, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out time);

    private static bool TrySpan(string text, out (TimeOnly Start, TimeOnly End) span)
    {
        span = default;
        var parts = text.Split('-');
        if (parts.Length != 2 || !TryTime(parts[0], out var start) || !TryTime(parts[1], out var end) || start == end)
        {
            return false;
        }

        span = (start, end);
        return true;
    }

    private static Error Invalid(string keyPath, string problem) => SindriErrors.ProfileInvalid.With($"{keyPath}: {problem}");
}
