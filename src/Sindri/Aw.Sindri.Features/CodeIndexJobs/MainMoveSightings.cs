namespace Aw.Sindri.Features.CodeIndexJobs;

/// <summary>
/// Since when 'code-index-main-move' has seen each repo's index behind its head, and since when the head has stood still (#6417). One for the process: the service is made anew each tick.
/// It is not stored: after a restart a build waits for the quiet time once more.
/// </summary>
internal sealed class MainMoveSightings
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, Sighting> _seen = new(StringComparer.Ordinal);

    internal Sighting See(string repo, string head, DateTimeOffset now)
    {
        lock (_gate)
        {
            var sighting = !_seen.TryGetValue(repo, out var last) ? new Sighting(head, now, now)
                : string.Equals(last.Head, head, StringComparison.Ordinal) ? last
                : last with { Head = head, HeadSince = now };
            _seen[repo] = sighting;
            return sighting;
        }
    }

    internal void Forget(string repo)
    {
        lock (_gate)
        {
            _ = _seen.Remove(repo);
        }
    }

    internal readonly record struct Sighting(string Head, DateTimeOffset HeadSince, DateTimeOffset BehindSince);
}
