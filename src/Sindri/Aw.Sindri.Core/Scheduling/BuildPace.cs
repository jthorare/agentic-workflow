namespace Aw.Sindri.Core.Scheduling;

/// <summary>
/// When 'code-index-main-move' builds after main moved (#6417): one build costs minutes of CPU and writes gigabytes, and every answer already names the commit it was read at.
/// It holds, per repo, since when the index has been behind and since when the head has stood still. One for the process; nothing is stored, so after a restart a build waits for the quiet time once more.
/// A first build, a run a person or a session asked for, and a rebuild under new structure rules never wait.
/// </summary>
public sealed class BuildPace(TimeProvider clock)
{
    /// <summary>Merges land in runs: a build waits until main has stood still this long, so one build covers the run.</summary>
    public static readonly TimeSpan Quiet = TimeSpan.FromMinutes(5);

    /// <summary>The least time from the last published build to the next, however quiet main is.</summary>
    public static readonly TimeSpan Gap = TimeSpan.FromMinutes(30);

    /// <summary>The longest an index stays behind before a build starts, on a main that is never quiet.</summary>
    public static readonly TimeSpan MostBehind = TimeSpan.FromMinutes(60);

    /// <summary>How long behind is no health problem: <see cref="MostBehind"/>, and time for a build to wait its turn and run.</summary>
    public static readonly TimeSpan Overdue = MostBehind + TimeSpan.FromMinutes(15);

    private readonly TimeProvider _clock = clock;

    /// <summary>The time the looks are dated with, for the service's own backoff too.</summary>
    public DateTimeOffset Now => _clock.GetUtcNow();

    private readonly Lock _gate = new();
    private readonly Dictionary<string, Sighting> _behind = new(StringComparer.Ordinal);

    /// <summary>Records that the repo's index is behind <paramref name="head"/>, and says whether the build still waits.</summary>
    /// <param name="repo">The repo.</param>
    /// <param name="head">The commit a build would index.</param>
    /// <param name="lastBuilt">When the newest build ended, when it succeeded.</param>
    /// <returns>True while the build waits.</returns>
    public bool Waits(string repo, string head, DateTimeOffset? lastBuilt)
    {
        var now = Now;
        lock (_gate)
        {
            var seen = !_behind.TryGetValue(repo, out var last) ? new Sighting(head, now, now)
                : string.Equals(last.Head, head, StringComparison.Ordinal) ? last
                : last with { Head = head, HeadSince = now };
            _behind[repo] = seen;
            var quiet = now - seen.HeadSince >= Quiet && (lastBuilt is not { } built || now - built >= Gap);
            return !quiet && now - seen.BehindSince < MostBehind;
        }
    }

    /// <summary>Forgets the repo: its index is at the head, or a build has started.</summary>
    /// <param name="repo">The repo.</param>
    public void Reset(string repo)
    {
        lock (_gate)
        {
            _ = _behind.Remove(repo);
        }
    }

    /// <summary>True when the repo is behind only because its build waits: seen behind, and not for longer than <see cref="Overdue"/>.</summary>
    /// <param name="repo">The repo.</param>
    public bool Expected(string repo)
    {
        lock (_gate)
        {
            return _behind.TryGetValue(repo, out var seen) && Now - seen.BehindSince < Overdue;
        }
    }

    private readonly record struct Sighting(string Head, DateTimeOffset HeadSince, DateTimeOffset BehindSince);
}
