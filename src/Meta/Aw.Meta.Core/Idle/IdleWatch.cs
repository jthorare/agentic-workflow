using System.Globalization;
using Aw.Meta.Core.Config;
using Aw.Meta.Core.Obligations;

namespace Aw.Meta.Core.Idle;

/// <summary>
/// The watch's idle rules, pure (#4913): each lane's clock starts at its first idle look (or its last activity, when that is
/// known and earlier), restarts on any activity, and reports LANE IDLE once the lane is past its limit and two looks agree.
/// The next report comes a whole limit later; a busy look prints LANE BUSY when a report was made and stops the clock.
/// </summary>
internal static class IdleWatch
{
    /// <summary>Takes one look.</summary>
    /// <param name="memory">The clocks so far.</param>
    /// <param name="readings">Each checked lane's state now; a lane with no reading (its limit is off, or it left the team) is forgotten.</param>
    /// <param name="now">The current time.</param>
    /// <param name="config">The limits and escalateAfter.</param>
    /// <returns>The lines, the new clocks, the nudges opened and settled, and the escalations.</returns>
    internal static IdleStep Step(IdleMemory memory, IReadOnlyList<IdleReading> readings, DateTimeOffset now, IdleConfig config)
    {
        ArgumentNullException.ThrowIfNull(memory);
        ArgumentNullException.ThrowIfNull(readings);
        ArgumentNullException.ThrowIfNull(config);
        var look = new Look(now, config);
        var entries = new Dictionary<string, IdleEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var reading in readings)
        {
            _ = memory.Entries.TryGetValue(reading.Lane, out var entry);
            if (config.Limit(reading.Lane) is { } limit && look.Next(reading, entry, limit) is { } next)
            {
                entries[reading.Lane] = next;
            }
        }

        return new IdleStep(look.Lines, new IdleMemory(entries), look.Opened, look.Settled, look.Escalations);
    }

    // One look's output and the clock it is judged by.
    private sealed class Look(DateTimeOffset now, IdleConfig config)
    {
        internal List<string> Lines { get; } = [];

        internal List<IdleNudge> Opened { get; } = [];

        internal List<string> Settled { get; } = [];

        internal List<IdleEscalation> Escalations { get; } = [];

        // The lane's clock after this look; null to forget it.
        internal IdleEntry? Next(IdleReading reading, IdleEntry? entry, TimeSpan limit)
        {
            switch (reading.State)
            {
                case IdleState.Busy:
                    Busy(reading, entry);
                    return null;
                case IdleState.Idle:
                case IdleState.Unseen:
                    return Tick(reading, Clock(reading, entry), limit);
                case IdleState.Unknown:
                default:
                    return entry;
            }
        }

        private void Busy(IdleReading reading, IdleEntry? entry)
        {
            if (entry is { Reported: true })
            {
                Lines.Add($"LANE BUSY {reading.Lane}");
                Settled.Add(reading.Lane);
            }
        }

        // The clock this look judges: a new one, or the kept one restarted when the lane did something since.
        private IdleEntry Clock(IdleReading reading, IdleEntry? entry)
        {
            var unseen = reading.State == IdleState.Unseen;
            var start = Start(reading.Activity);
            if (entry is null || entry.Unseen != unseen)
            {
                return new IdleEntry(start, start, reading.Activity, Pending: false, entry?.Count ?? 0, entry?.Reported ?? false, unseen);
            }

            if (!Moved(reading.Activity, entry.Activity))
            {
                return entry;
            }

            // A short turn between two looks (an answer to a nudge, say) restarts the clock; only a busy look ends the streak.
            if (entry.Reported)
            {
                Settled.Add(reading.Lane);
            }

            return entry with { Since = start, Mark = start, Activity = reading.Activity, Pending = false };
        }

        // The stretch starts at the last activity when that is known and past, else now.
        private DateTimeOffset Start(DateTimeOffset? activity) => activity is { } at && at < now ? at : now;

        private static bool Moved(DateTimeOffset? activity, DateTimeOffset? seen) => activity is { } at && (seen is not { } before || at > before);

        private IdleEntry Tick(IdleReading reading, IdleEntry entry, TimeSpan limit)
        {
            if (now - entry.Mark < limit)
            {
                return entry with { Pending = false };
            }

            if (!entry.Pending)
            {
                return entry with { Pending = true };
            }

            var minutes = (int)(now - entry.Since).TotalMinutes;
            if (entry.Unseen)
            {
                Lines.Add(entry.Activity is null
                    ? string.Create(CultureInfo.InvariantCulture, $"LANE IDLE? {reading.Lane} {minutes}m: its state can't be read")
                    : string.Create(CultureInfo.InvariantCulture, $"LANE IDLE? {reading.Lane} {minutes}m since its last message"));
                return entry with { Mark = now, Pending = false, Reported = true };
            }

            var count = entry.Count + 1;
            Lines.Add(string.Create(CultureInfo.InvariantCulture, $"LANE IDLE {reading.Lane} {minutes}m"));
            Opened.Add(new IdleNudge(reading.Lane, reading.Session, reading.LaneSend, now, minutes));
            if (count == config.EscalateAfter)
            {
                Escalations.Add(new IdleEscalation(reading.Lane, count, minutes));
            }

            return entry with { Mark = now, Pending = false, Count = count, Reported = true };
        }
    }
}
