using Aw.Meta.Core.Events;

namespace Aw.Meta.Features.ProblemSync;

/// <summary>The edges between what meta remembered and what the file says now.</summary>
/// <param name="Next">What to remember from now on.</param>
/// <param name="Events">The events for the edges, in a fixed order: opened, changed and escalated by key, then resolved by key, then overridden in file order.</param>
internal sealed record ProblemDiff(ProblemMemory Next, IReadOnlyList<MetaEvent> Events)
{
    /// <summary>Compares the memory with the file. A null snapshot is a missing file: no problem is open and no override is held.</summary>
    /// <param name="session">The session id.</param>
    /// <param name="previous">What was remembered.</param>
    /// <param name="current">What the file says now; null when the session has no file.</param>
    /// <param name="now">The time of the events.</param>
    /// <returns>The new memory and the events.</returns>
    internal static ProblemDiff Compute(string session, ProblemMemory previous, GuardSnapshot? current, DateTimeOffset now)
    {
        var problems = current?.Problems ?? [];
        var overrides = current?.Overrides ?? [];
        var open = new Dictionary<string, ProblemState>(StringComparer.Ordinal);
        foreach (var p in problems)
        {
            open[p.Key] = ProblemState.Of(p);
        }

        List<MetaEvent> events =
        [
            .. problems.SelectMany(p => Edges(session, previous, p, now)),
            .. previous.Open.Where(e => !open.ContainsKey(e.Key)).OrderBy(static e => e.Key, StringComparer.Ordinal).Select(e => MetaEvents.ProblemResolved(now, session, e.Value.Facts(e.Key))),
            .. overrides.Where(o => !previous.SeenOverrides.Contains(IdOf(o), StringComparer.Ordinal)).Select(o => MetaEvents.ProblemOverridden(now, session, o)),
        ];
        List<string> held = [.. overrides.Select(IdOf).Distinct(StringComparer.Ordinal)];
        return new ProblemDiff(new ProblemMemory(open, held), events);
    }

    // What dedupes an override: the file keeps only the last 50, so the pair (hash, at) names one.
    private static string IdOf(OverrideFacts o) => o.Hash + "|" + o.At;

    // The edges of one problem the file holds: opened when it was not remembered; otherwise changed on another kind or tier, and
    // escalated on the first deny after advice.
    private static IEnumerable<MetaEvent> Edges(string session, ProblemMemory previous, ProblemFacts problem, DateTimeOffset now)
    {
        if (!previous.Open.TryGetValue(problem.Key, out var before))
        {
            yield return MetaEvents.ProblemOpened(now, session, problem);
            yield break;
        }

        if (!string.Equals(before.Kind, problem.Kind, StringComparison.Ordinal) || !string.Equals(before.Tier, problem.Tier, StringComparison.Ordinal))
        {
            yield return MetaEvents.ProblemChanged(now, session, problem, before.Kind, before.Tier);
        }

        if (before.Denies == 0 && problem.Denies > 0 && problem.Advisories > 0)
        {
            yield return MetaEvents.ProblemEscalated(now, session, problem);
        }
    }
}
