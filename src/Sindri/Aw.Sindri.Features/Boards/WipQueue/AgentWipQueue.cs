using Aw.Kernel.Registration;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards.WipQueue;

/// <summary>
/// The cards that wait for a free agent slot, and the slots given out a moment ago, for one process. Nothing here is stored: the waiting line itself is
/// in the card's message queue, and after a restart the delivery pass asks for each one again, oldest first.
/// </summary>
/// <param name="clock">The time.</param>
[AwService(AwServiceLifetime.Singleton)]
internal sealed class AgentWipQueue(TimeProvider clock) : IDisposable
{
    // why: a waiting card asks at every delivery pass (2 s); one that stopped asking left the column, is hands-off or was taken back, and must not hold the cards behind it
    private static readonly TimeSpan _asks = TimeSpan.FromSeconds(20);

    private static readonly TimeSpan _current = TimeSpan.FromSeconds(1);

    // why: a launch shows in the launches view a moment after it was asked for; until then its slot is only known here
    private static readonly TimeSpan _shows = TimeSpan.FromMinutes(1);

    private readonly TimeProvider _clock = clock;
    private readonly Dictionary<BoardCardId, AgentWipWaiting> _waiting = [];
    private readonly Dictionary<BoardCardId, (BoardId Board, DateTimeOffset At)> _given = [];
    private (IReadOnlyList<RunningCardAgent> Agents, DateTimeOffset At)? _seen;
    private readonly Lock _gate = new();

    /// <summary>The oldest request a slot that was given out may still wait for.</summary>
    internal DateTimeOffset Oldest => _clock.GetUtcNow() - _shows;

    /// <summary>One look at the slots at a time, so two cards never take the same one. The limiter waits for it and releases it.</summary>
    internal SemaphoreSlim Turn { get; } = new(1, 1);

    /// <summary>The agents as they were read less than a second ago, or null when it is time to read them again.</summary>
    // why: every waiting card asks in the same delivery pass, and one reading serves them all. What it can miss is a slot given out since, and _given holds that
    internal IReadOnlyList<RunningCardAgent>? Seen
    {
        get
        {
            lock (_gate)
            {
                return _seen is { } seen && _clock.GetUtcNow() - seen.At < _current ? seen.Agents : null;
            }
        }
    }

    /// <summary>Keeps a reading of the agents.</summary>
    internal void See(IReadOnlyList<RunningCardAgent> agents)
    {
        lock (_gate)
        {
            _seen = (agents, _clock.GetUtcNow());
        }
    }

    /// <summary>Puts the card in the queue, or notes that it still waits.</summary>
    /// <param name="card">The card.</param>
    /// <param name="limit">Its board's own limit.</param>
    /// <param name="since">When its line was kept; null for a line that comes now.</param>
    /// <returns>The queue in its order.</returns>
    internal IReadOnlyList<AgentWipWaiting> Ask(BoardCardRow card, int? limit, DateTimeOffset? since)
    {
        lock (_gate)
        {
            var now = _clock.GetUtcNow();
            var was = Fresh(now).FirstOrDefault(w => w.Card == card.Id && Same(w.Column, card.Column));
            _waiting[card.Id] = new AgentWipWaiting(card.Id, card.Board, card.Column, limit, since ?? was?.Since ?? now, now) { Stop = was?.Stop ?? AgentWipStop.None };
            return Ordered(Fresh(now));
        }
    }

    /// <summary>The slots that are taken on each board: the agents that work, and the slots whose launch does not show yet.</summary>
    internal IReadOnlyDictionary<BoardId, int> Taken(IReadOnlyList<RunningCardAgent> agents)
    {
        lock (_gate)
        {
            var now = _clock.GetUtcNow();
            foreach (var (card, given) in _given.ToList())
            {
                if (now - given.At > _shows || agents.Any(a => a.Card == card && a.RequestedAt >= given.At))
                {
                    _ = _given.Remove(card);
                }
            }

            return agents.Where(static a => a.Works).Select(static a => a.Board).Concat(_given.Values.Select(static g => g.Board))
                .GroupBy(static b => b).ToDictionary(static g => g.Key, static g => g.Count());
        }
    }

    /// <summary>Gives the card a slot: it waits no more.</summary>
    internal void Give(BoardCardRow card)
    {
        lock (_gate)
        {
            _ = _waiting.Remove(card.Id);
            _given[card.Id] = (card.Board, _clock.GetUtcNow());
        }
    }

    /// <summary>Takes back a slot that started no agent.</summary>
    internal void Back(BoardCardId card)
    {
        lock (_gate)
        {
            _ = _given.Remove(card);
        }
    }

    /// <summary>The card stays in the queue.</summary>
    internal void Hold(BoardCardId card, AgentWipStop stop)
    {
        lock (_gate)
        {
            if (_waiting.TryGetValue(card, out var waiting))
            {
                _waiting[card] = waiting with { Stop = stop };
            }
        }
    }

    /// <summary>The card waits for no slot.</summary>
    internal void Leave(BoardCardId card)
    {
        lock (_gate)
        {
            _ = _waiting.Remove(card);
        }
    }

    /// <summary>Where the card stands among the cards held by the same limit; null when it waits for none.</summary>
    /// <param name="card">The card.</param>
    /// <param name="column">The column it is in now.</param>
    internal AgentWipPlace? Place(BoardCardId card, string column)
    {
        lock (_gate)
        {
            var held = Ordered(Fresh(_clock.GetUtcNow()).Where(static w => w.Stop != AgentWipStop.None));
            if (held.FirstOrDefault(w => w.Card == card && Same(w.Column, column)) is not { } own)
            {
                return null;
            }

            var line = held.Where(w => w.Stop == own.Stop && (own.Stop == AgentWipStop.Host || w.Board == own.Board)).ToList();
            return new AgentWipPlace(line.IndexOf(own) + 1, line.Count, own.Since);
        }
    }

    public void Dispose() => Turn.Dispose();

    private IEnumerable<AgentWipWaiting> Fresh(DateTimeOffset now) => _waiting.Values.Where(w => now - w.Asked <= _asks);

    private static List<AgentWipWaiting> Ordered(IEnumerable<AgentWipWaiting> waiting) =>
        [.. waiting.OrderBy(static w => w.Since).ThenBy(static w => w.Card.Value, StringComparer.Ordinal)];

    private static bool Same(string one, string other) => string.Equals(one, other, StringComparison.OrdinalIgnoreCase);
}
