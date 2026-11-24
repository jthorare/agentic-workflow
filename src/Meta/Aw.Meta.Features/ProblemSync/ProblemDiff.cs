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
        var events = new List<MetaEvent>();
        var open = new Dictionary<string, ProblemState>(StringComparer.Ordinal);
        foreach (var p in current?.Problems ?? [])
        {
            open[p.Key] = new ProblemState(p.Kind, p.Resource, p.Tool, p.Failures, p.Denies, p.Advisories);
            if (!previous.Open.TryGetValue(p.Key, out var before))
            {
                events.Add(MetaEvents.ProblemOpened(now, session, p.Key, p.Kind, p.Resource, p.Tool, p.Failures, p.Denies, p.Advisories, p.DistinctErrors, p.Tier));
                continue;
            }

            if (!string.Equals(before.Kind, p.Kind, StringComparison.Ordinal) || !string.Equals(before.Tier, p.Tier, StringComparison.Ordinal))
            {
                events.Add(MetaEvents.ProblemChanged(now, session, p.Key, p.Kind, p.Resource, p.Tool, p.Failures, p.Denies, p.Advisories, p.DistinctErrors, p.Tier, before.Kind, before.Tier));
            }

            if (before.Denies == 0 && p.Denies > 0 && p.Advisories > 0)
            {
                events.Add(MetaEvents.ProblemEscalated(now, session, p.Key, p.Kind, p.Resource, p.Tool, p.Failures, p.Denies, p.Advisories, p.DistinctErrors, p.Tier));
            }
        }

        foreach (var (key, before) in previous.Open.OrderBy(static e => e.Key, StringComparer.Ordinal))
        {
            if (!open.ContainsKey(key))
            {
                events.Add(MetaEvents.ProblemResolved(now, session, key, before.Kind, before.Resource, before.Tool, before.Failures, before.Denies, before.Advisories, before.Tier));
            }
        }

        var seen = new HashSet<string>(previous.SeenOverrides, StringComparer.Ordinal);
        var held = new List<string>();
        foreach (var o in current?.Overrides ?? [])
        {
            if (!seen.Contains(o.Id))
            {
                events.Add(MetaEvents.ProblemOverridden(now, session, o.Hash, o.Kind, o.Reason, o.At));
            }

            if (!held.Contains(o.Id, StringComparer.Ordinal))
            {
                held.Add(o.Id);
            }
        }

        return new ProblemDiff(new ProblemMemory(open, held), events);
    }
}
