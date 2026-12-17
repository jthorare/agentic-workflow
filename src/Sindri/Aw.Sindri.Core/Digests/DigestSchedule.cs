using Aw.Kernel;

namespace Aw.Sindri.Core.Digests;

/// <summary>
/// When the daily digest is due (issue 5255): one local time a day in one timezone, held while the quiet hours last. A due time that was missed is caught up once, whatever the number of days
/// missed. A delivery time a spring-forward skips is due at the first valid instant after it, and one a fall-back repeats is due at its first occurrence only, so each day has one.
/// </summary>
public sealed class DigestSchedule
{
    /// <summary>The delivery time when the profile names none.</summary>
    public const string DefaultAt = "09:00";

    private DigestSchedule(string timezone) => Timezone = timezone;

    /// <summary>The timezone the times are read in.</summary>
    public string Timezone { get; }

    /// <summary>Reads the profile's times.</summary>
    /// <param name="timezone">'digest.timezone', or null for <paramref name="machineZone"/>.</param>
    /// <param name="at">'digest.at', or null for <see cref="DefaultAt"/>.</param>
    /// <param name="quietHours">'digest.quietHours', or null for none.</param>
    /// <param name="machineZone">The machine's own timezone id.</param>
    /// <returns>The schedule, or SND-PROFILE-002 naming the key that does not read.</returns>
    public static Result<DigestSchedule> From(string? timezone, string? at, string? quietHours, string machineZone) => throw new NotSupportedException();

    /// <summary>The due time to deliver now.</summary>
    /// <param name="handled">The last due time that was delivered or had nothing to say.</param>
    /// <param name="now">The time now.</param>
    /// <returns>The newest due time after <paramref name="handled"/>, or null when none passed or the quiet hours hold it.</returns>
    public DateTimeOffset? Due(DateTimeOffset handled, DateTimeOffset now) => throw new NotSupportedException();

    /// <summary>The first due time after <paramref name="after"/>, before any quiet hours move its delivery.</summary>
    /// <param name="after">The instant to start after.</param>
    /// <returns>The due time.</returns>
    public DateTimeOffset Next(DateTimeOffset after) => throw new NotSupportedException();
}
