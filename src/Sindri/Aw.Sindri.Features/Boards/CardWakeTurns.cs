using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>What the delivery remembers between its passes, for one process. The pass and a wake's own delivery both use it.</summary>
/// <param name="clock">The time.</param>
internal sealed class CardWakeTurns(TimeProvider clock)
{
    private static readonly TimeSpan _after = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _longest = TimeSpan.FromMinutes(30);

    private static readonly TimeSpan _firstLook = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan _tooOld = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan _longestLook = TimeSpan.FromMinutes(5);

    private readonly Dictionary<LaunchId, DateTimeOffset> _sent = [];
    private readonly Dictionary<LaunchId, DateTimeOffset> _refused = [];
    private readonly Dictionary<LaunchId, DateTimeOffset> _delivered = [];

    // the launches whose input box holds a text that Sindri typed without Enter
    private readonly HashSet<LaunchId> _unentered = [];

    private readonly Dictionary<string, DateTimeOffset> _askAgain = new(StringComparer.Ordinal);

    private readonly Dictionary<string, int> _failures = new(StringComparer.Ordinal);

    private readonly Dictionary<string, CardWakeTyped> _typed = new(StringComparer.Ordinal);

    private readonly Dictionary<string, (int Times, DateTimeOffset Next)> _looks = new(StringComparer.Ordinal);

    private readonly HashSet<LaunchId> _unready = [];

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

    /// <summary>Notes which ended turn takes a message, right before it is typed. The time of the first send stays.</summary>
    internal void Typing(string request, DateTimeOffset turn, bool again = false)
    {
        lock (_gate)
        {
            var first = again ? _typed.GetValueOrDefault(request) : null;
            _typed[request] = (first ?? new CardWakeTyped(turn, clock.GetUtcNow())) with { Turn = turn, Twice = again };
            _ = _looks.Remove(request);
        }
    }

    /// <summary>Changes what is known about a typed message; nothing for one this process did not type.</summary>
    internal void Note(string request, Func<CardWakeTyped, CardWakeTyped> change)
    {
        lock (_gate)
        {
            if (_typed.TryGetValue(request, out var typed))
            {
                _typed[request] = change(typed);
            }
        }
    }

    /// <summary>Whether a resumed agent has shown no input box for so long that a person must look.</summary>
    internal bool Unready(LaunchId launch)
    {
        lock (_gate)
        {
            return _unready.Contains(launch);
        }
    }

    internal void Ready(LaunchId launch, bool ready)
    {
        lock (_gate)
        {
            _ = ready ? _unready.Remove(launch) : _unready.Add(launch);
        }
    }

    /// <summary>When this process typed an uncertain message, or null.</summary>
    internal CardWakeTyped? Typed(string request)
    {
        lock (_gate)
        {
            return _typed.GetValueOrDefault(request);
        }
    }

    /// <summary>Forgets a message whose fate is known.</summary>
    internal void Known(string request)
    {
        lock (_gate)
        {
            _ = _typed.Remove(request);
            _ = _looks.Remove(request);
        }
    }

    /// <summary>Whether it is time to look for an uncertain message in the conversation: at once, then less and less often.</summary>
    internal bool MayLook(string request)
    {
        lock (_gate)
        {
            var now = clock.GetUtcNow();
            var (times, next) = _looks.GetValueOrDefault(request);
            if (times > 0 && now < next)
            {
                return false;
            }

            var pause = _firstLook * Math.Pow(2, Math.Min(times, 10));
            _looks[request] = (times + 1, now + (pause < _longestLook ? pause : _longestLook));
            return true;
        }
    }

    /// <summary>Whether a message may go out once more: long enough after it was typed to be in the conversation, and not so late that nobody expects it.</summary>
    internal bool MayRepeat(CardWakeTyped typed) => clock.GetUtcNow() - typed.At is var age && age >= _after && age < _tooOld;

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
