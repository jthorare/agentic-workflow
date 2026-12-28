using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>What the delivery remembers between its passes, for one process. The pass and a wake's own delivery both use it.</summary>
/// <param name="clock">The time.</param>
internal sealed class CardWakeTurns(TimeProvider clock)
{
    private static readonly TimeSpan _after = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _longest = TimeSpan.FromMinutes(30);

    private readonly Dictionary<LaunchId, DateTimeOffset> _sent = [];
    private readonly Dictionary<LaunchId, DateTimeOffset> _refused = [];
    private readonly Dictionary<LaunchId, DateTimeOffset> _delivered = [];

    // the launches whose input box holds a text that Sindri typed without Enter
    private readonly HashSet<LaunchId> _unentered = [];

    private readonly Dictionary<string, DateTimeOffset> _askAgain = new(StringComparer.Ordinal);

    private readonly Dictionary<string, int> _failures = new(StringComparer.Ordinal);

    private readonly Lock _gate = new();

    // why: the delivery asks for an agent once per line, so a start that fails later is not asked again every two seconds
    internal bool MayAsk(string request)
    {
        lock (_gate)
        {
            return !_askAgain.TryGetValue(request, out var at) || clock.GetUtcNow() >= at;
        }
    }

    internal void Asked(string request, bool refused)
    {
        lock (_gate)
        {
            _ = _failures.Remove(request);
            _askAgain[request] = refused ? clock.GetUtcNow() + _after : DateTimeOffset.MaxValue;
        }
    }

    /// <summary>A refused start: the next one comes later each time.</summary>
    internal void Failed(string request)
    {
        lock (_gate)
        {
            var before = _failures.GetValueOrDefault(request);
            _failures[request] = before + 1;
            var pause = _after * Math.Pow(2, Math.Min(before, 10));
            _askAgain[request] = clock.GetUtcNow() + (pause < _longest ? pause : _longest);
        }
    }

    /// <summary>Since when it remembers. What the process before typed is not known here.</summary>
    internal DateTimeOffset Since { get; } = clock.GetUtcNow();

    // why: the turn-ended mark stays until the prompt hook runs, so one mark takes one message. A message that began no turn leaves the mark as it is, and the next one waits only so long (issue 7089)
    internal bool Due(LaunchId launch, DateTimeOffset turn, DateTimeOffset now)
    {
        lock (_gate)
        {
            var justTyped = _sent.TryGetValue(launch, out var used) && used == turn && _delivered.TryGetValue(launch, out var typed) && now - typed < _after;
            return !justTyped && !(_refused.TryGetValue(launch, out var at) && now - at < _after);
        }
    }

    /// <summary>Whether this turn's mark took a message already.</summary>
    internal bool Took(LaunchId launch, DateTimeOffset turn)
    {
        lock (_gate)
        {
            return _sent.TryGetValue(launch, out var used) && used == turn;
        }
    }

    internal void Sent(LaunchId launch, DateTimeOffset turn, DateTimeOffset now)
    {
        lock (_gate)
        {
            _sent[launch] = turn;
            _delivered[launch] = now;
        }
    }

    // when a message was last typed into the launch's session: the idle sweep counts from it
    internal DateTimeOffset? DeliveredAt(LaunchId launch)
    {
        lock (_gate)
        {
            return _delivered.TryGetValue(launch, out var at) ? at : null;
        }
    }

    // why: two texts must not run together, so nothing is typed until the box is seen empty (issue 7127)
    internal void Unentered(LaunchId launch, bool holds)
    {
        lock (_gate)
        {
            _ = holds ? _unentered.Add(launch) : _unentered.Remove(launch);
        }
    }

    internal bool HoldsText(LaunchId launch)
    {
        lock (_gate)
        {
            return _unentered.Contains(launch);
        }
    }

    internal void Refused(LaunchId launch, DateTimeOffset now)
    {
        lock (_gate)
        {
            _refused[launch] = now;
        }
    }
}
