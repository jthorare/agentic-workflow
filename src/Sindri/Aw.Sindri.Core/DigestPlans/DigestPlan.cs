using Aw.Sindri.Core.Digests;

namespace Aw.Sindri.Core.DigestPlans;

/// <summary>
/// What goes in a digest (issue 5255). It is delivered when something changed since the last one: a decision or failure no digest had yet, a failure that happened again, or a recovery.
/// Once it is delivered it lists every decision and failure still open, old ones too. Decisions that only kept waiting make no digest of their own.
/// </summary>
public static class DigestPlan
{
    /// <summary>The record made when the digest is first seen turned on: it delivers nothing, and leaves every open row to be new in the first digest.</summary>
    /// <param name="moment">Now, as its own due time.</param>
    /// <param name="open">What waits on the owner now.</param>
    /// <returns>The mark.</returns>
    public static DigestRecord Opened(DigestMoment moment, IReadOnlyList<DigestOpen> open)
    {
        ArgumentNullException.ThrowIfNull(moment);
        ArgumentNullException.ThrowIfNull(open);
        IReadOnlyList<string> failing = [.. Recoverable(open).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        return new DigestRecord(moment.Due, moment.Now, Since: moment.Now, moment.Cursor, moment.Timezone, failing, Recovered: [], Known: []);
    }

    /// <summary>How a due time ends: a digest, or a mark when nothing changed.</summary>
    /// <param name="last">The record before it.</param>
    /// <param name="moment">The due time.</param>
    /// <param name="runs">What failed and recovered since <paramref name="last"/>.</param>
    /// <param name="open">What waits on the owner now.</param>
    /// <returns>The record; its digest is null when there is nothing to say.</returns>
    public static DigestRecord At(DigestRecord last, DigestMoment moment, DigestRuns runs, IReadOnlyList<DigestOpen> open)
    {
        ArgumentNullException.ThrowIfNull(last);
        ArgumentNullException.ThrowIfNull(moment);
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(open);
        var lines = Lines(last, runs, open);
        var changed = lines.Exists(static l => l.Entry.New || l.Entry.Failures > 0 || l.Part == Part.Recovery);
        var recovered = runs.Recovered.ToHashSet(StringComparer.Ordinal);
        IReadOnlyList<string> failing = [.. runs.Failing.Concat(Recoverable(open).Where(k => !recovered.Contains(k))).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        return new DigestRecord(
            moment.Due,
            moment.Now,
            Since: last.Digest is null ? last.Since : last.At,
            moment.Cursor,
            moment.Timezone,
            failing,
            runs.Recovered,
            Known: [.. open.Select(static o => o.Mark).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)],
            changed ? new DailyDigest(Groups([.. lines.Take(DailyDigest.MaxEntries)]), Math.Max(0, lines.Count - DailyDigest.MaxEntries)) : null);
    }

    private static IEnumerable<string> Recoverable(IReadOnlyList<DigestOpen> open) =>
        open.Select(static o => o.FailureOf).OfType<string>().Where(DigestOutcome.CanRecover);

    // Every line, the ones that matter most first, since the limit cuts from the end: failures, then decisions, then recoveries; inside each the new ones first, then the oldest.
    private static List<Line> Lines(DigestRecord last, DigestRuns runs, IReadOnlyList<DigestOpen> open)
    {
        var known = last.Known.ToHashSet(StringComparer.Ordinal);
        var recovered = runs.Recovered.ToHashSet(StringComparer.Ordinal);
        var failures = open
            .Select(static o => (Open: o, Key: o.FailureOf))
            .Where(x => x.Key is { } of && !recovered.Contains(of))
            .GroupBy(static x => x.Key ?? string.Empty, static x => x.Open, StringComparer.Ordinal)
            .Select(g => Failure([.. g], known, runs.FailuresOf(g.Key)));
        var decisions = open.Where(static o => o.FailureOf is null)
            .Select(o => new Line(Part.Decision, o.Project, Entry(o, !known.Contains(o.Mark), failures: 0)));
        return
        [
            .. failures.Concat(decisions).OrderBy(static l => l.Part).ThenByDescending(static l => l.Entry.New).ThenBy(static l => l.Entry.Since).ThenBy(static l => l.Entry.Key, StringComparer.Ordinal),
            .. runs.Back.Select(static o => new Line(Part.Recovery, Project: null, new DigestEntry(o.Key, WorksAgain(o.Key), Repo: null, o.At, o.Route, New: true))),
        ];
    }

    // One line for everything that failed the same way: the newest row, new when any of them is.
    private static Line Failure(List<DigestOpen> rows, HashSet<string> known, int failures)
    {
        var newest = rows.MaxBy(static r => r.Since) ?? rows[0];
        return new Line(Part.Failure, newest.Project, Entry(newest, rows.Exists(r => !known.Contains(r.Mark)), failures));
    }

    private static DigestEntry Entry(DigestOpen open, bool isNew, int failures) => new(open.Key, open.Title, open.Repo, open.Since, open.Route, isNew, failures);

    // 'service:index-sync' -> 'Service index-sync works again': the two words before ':' are the ones DigestOutcome writes
    private static string WorksAgain(string key)
    {
        var colon = key.IndexOf(':', StringComparison.Ordinal);
        return $"{char.ToUpperInvariant(key[0])}{key[1..colon]} {key[(colon + 1)..]} works again";
    }

    private static IReadOnlyList<DigestGroup> Groups(List<Line> lines) =>
    [
        .. lines.GroupBy(static l => l.Project, StringComparer.Ordinal)
            .OrderBy(static g => g.Key is null).ThenBy(static g => g.Key, StringComparer.Ordinal)
            .Select(static g => new DigestGroup(g.Key, Of(g, Part.Decision), Of(g, Part.Failure), Of(g, Part.Recovery))),
    ];

    private static IReadOnlyList<DigestEntry> Of(IEnumerable<Line> lines, Part part) => [.. lines.Where(l => l.Part == part).Select(static l => l.Entry)];

    // The order is the order the limit keeps them in.
    private enum Part
    {
        Failure,
        Decision,
        Recovery,
    }

    private sealed record Line(Part Part, string? Project, DigestEntry Entry);
}
