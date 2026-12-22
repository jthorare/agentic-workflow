using System.Diagnostics.CodeAnalysis;

namespace Aw.Sindri.Core.Evolve;

/// <summary>
/// Groups review outcomes into corrections (plan position 09 of issue 5222). Only independent confirmed fixes count: a retry, a repeated comment,
/// a failed reply or an open finding adds nothing, and an accepted tradeoff or a false positive counts against the correction.
/// </summary>
[SuppressMessage("Meziantou.Analyzer", "MA0182:Internal type is apparently never used", Justification = "The correction ingest calls it; the review receipt that feeds it lands with plan position 03.")]
internal static class CorrectionGroups
{
    /// <summary>The fewest independent confirmed fixes that nominate a correction.</summary>
    public const int MinSupport = 2;

    /// <summary>Groups the outcomes.</summary>
    /// <param name="outcomes">The outcomes, in any order.</param>
    /// <returns>One candidate per target and normalized title, ordered by target then title.</returns>
    public static IReadOnlyList<CorrectionCandidate> Group(IEnumerable<CorrectionOutcome> outcomes)
    {
        ArgumentNullException.ThrowIfNull(outcomes);

        // why: the same observation seen twice is a retry; keep its first sighting only
        var seen = outcomes.OrderBy(static o => o.Sequence).DistinctBy(static o => o.At).ToList();
        return [.. seen
            .GroupBy(static o => (o.Target, Title: ProposalTitles.Normalized(o.Title)))
            .OrderBy(static g => g.Key.Target, StringComparer.Ordinal)
            .ThenBy(static g => g.Key.Title, StringComparer.Ordinal)
            .Select(static g => Candidate(g.Key.Target, [.. g]))];
    }

    private static CorrectionCandidate Candidate(string target, List<CorrectionOutcome> group)
    {
        var fixes = group.Where(static o => o.Disposition == CorrectionDisposition.ConfirmedFix).ToList();
        var support = fixes.Select(static o => o.LineageKey).Distinct(StringComparer.Ordinal).Count();
        // why: an accepted tradeoff or a false positive on the same correction is evidence against it; either sends it to private inspection
        var contradicting = group.Where(static o => o.Disposition is CorrectionDisposition.AcceptedTradeoff or CorrectionDisposition.FalsePositive)
            .Select(static o => o.LineageKey).Distinct(StringComparer.Ordinal).Count();
        var route = support >= MinSupport && contradicting == 0 ? CorrectionRoute.Nominate
            : support >= 1 && contradicting >= 1 ? CorrectionRoute.Inspect
            : CorrectionRoute.Wait;
        var title = (fixes.Count > 0 ? fixes[0] : group[0]).Title;
        return new CorrectionCandidate(target, title, support, contradicting, route,
            [.. fixes.Select(static o => o.SourceRef).Distinct(StringComparer.Ordinal)],
            [.. fixes.Select(static o => o.Provider).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)]);
    }
}
