using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Home;

/// <summary>
/// What each Home source's last read was (issue 5250), kept in memory for the serve process: the collectors write it each pass and the Home read prints it.
/// It is not stored: after a restart every source is 'unavailable' ("not read yet") until its first pass, within a minute, so an empty Home never claims more than was read.
/// </summary>
/// <param name="clock">The clock a read's age is measured by.</param>
public sealed class HomeSourceBoard(TimeProvider clock)
{
    /// <summary>How old a good read may be before the source counts as stale (home spec §5.5).</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(5);

    private readonly Lock _gate = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly Dictionary<HomeRowId, DateTimeOffset> _resets = [];

    /// <summary>Names a source Home reads, so it shows as not read yet until its first pass.</summary>
    /// <param name="name">The source's name.</param>
    public void Expect(string name)
    {
        lock (_gate)
        {
            _ = _entries.TryAdd(name, new Entry(LastGood: null, Failure: null, NotSetUp: false));
        }
    }

    /// <summary>Records one read of <paramref name="read"/>'s source: a good one moves its last good read, a failed one and one of a source that is not set up keep it and store the reason.</summary>
    /// <param name="read">How the read went.</param>
    public void Record(HomeSourceRead read)
    {
        ArgumentNullException.ThrowIfNull(read);
        lock (_gate)
        {
            var before = _entries.GetValueOrDefault(read.Name);
            _entries[read.Name] = read.Ok ? new Entry(clock.GetUtcNow(), Failure: null, NotSetUp: false) : new Entry(before?.LastGood, read.Reason ?? "the read failed", read.NotSetUp);
        }
    }

    /// <summary>Takes the reset times of a source's limited rows from its latest read; they replace the ones of the read before.</summary>
    /// <param name="rows">The rows the read made.</param>
    public void NoteResets(IReadOnlyList<HomeRaise> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        lock (_gate)
        {
            _resets.Clear();
            foreach (var raise in rows)
            {
                if (raise.ResetsAt is { } at)
                {
                    _resets[raise.Row.Id] = at;
                }
            }
        }
    }

    /// <summary>When a limited row's limit resets, or null when the latest read said none.</summary>
    /// <param name="id">The row.</param>
    /// <returns>The time.</returns>
    public DateTimeOffset? ResetsAt(HomeRowId id)
    {
        lock (_gate)
        {
            return _resets.TryGetValue(id, out var at) ? at : null;
        }
    }

    /// <summary>Every source in name order, as it stands now.</summary>
    /// <returns>The sources.</returns>
    public IReadOnlyList<HomeSourceHealth> Current()
    {
        var now = clock.GetUtcNow();
        lock (_gate)
        {
            return [.. _entries.OrderBy(static e => e.Key, StringComparer.Ordinal).Select(e => Health(e.Key, e.Value, now))];
        }
    }

    private static HomeSourceHealth Health(string name, Entry entry, DateTimeOffset now)
    {
        if (entry.Failure is { } failure)
        {
            return new HomeSourceHealth(name, entry.NotSetUp ? HomeSourceState.NotSetUp : HomeSourceState.Unavailable, entry.LastGood, failure);
        }

        if (entry.LastGood is not { } good)
        {
            return new HomeSourceHealth(name, HomeSourceState.Unavailable, LastGoodRead: null, "not read yet since Sindri started");
        }

        return now - good > StaleAfter
            ? new HomeSourceHealth(name, HomeSourceState.Stale, good, "not read in the last 5 minutes")
            : new HomeSourceHealth(name, HomeSourceState.Ok, good);
    }

    private sealed record Entry(DateTimeOffset? LastGood, string? Failure, bool NotSetUp);
}
