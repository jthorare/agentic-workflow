using System.Globalization;

namespace Aw.Sindri.Core.Messages;

/// <summary>
/// The sync's state in words (messages spec §5.3), the one rule the status route and the messages:sync doctor row share: not connected, waiting for the first
/// read, live while the last read is at most two poll periods old, else offline since the last read. Release 1 polls every 30 s.
/// </summary>
public static class MessagesSyncWords
{
    /// <summary>How often the Release 1 sync polls.</summary>
    public static readonly TimeSpan PollEvery = TimeSpan.FromSeconds(30);

    /// <summary>The header's words.</summary>
    /// <param name="connected">Whether the slack:messages connection exists.</param>
    /// <param name="lastRead">When the sync last read Slack, or null.</param>
    /// <param name="now">The time now.</param>
    /// <param name="zone">The owner's time zone, for the clock time.</param>
    /// <returns>'Not connected', 'Waiting for the first read', 'Live (polling every 30 s)' or 'Offline: last read 09:41'.</returns>
    public static string Of(bool connected, DateTimeOffset? lastRead, DateTimeOffset now, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        if (!connected)
        {
            return "Not connected";
        }

        if (lastRead is not { } read)
        {
            return "Waiting for the first read";
        }

        return IsLive(read, now)
            ? "Live (polling every 30 s)"
            : string.Create(CultureInfo.InvariantCulture, $"Offline: last read {TimeZoneInfo.ConvertTime(read, zone):HH:mm}");
    }

    /// <summary>Whether a read at <paramref name="lastRead"/> is recent enough to call the sync live.</summary>
    /// <param name="lastRead">The last read.</param>
    /// <param name="now">The time now.</param>
    /// <returns>True within two poll periods.</returns>
    public static bool IsLive(DateTimeOffset lastRead, DateTimeOffset now) => now - lastRead <= PollEvery * 2;
}
