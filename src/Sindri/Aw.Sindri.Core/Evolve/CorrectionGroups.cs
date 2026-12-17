using System.Diagnostics.CodeAnalysis;

namespace Aw.Sindri.Core.Evolve;

/// <summary>
/// Groups review outcomes into corrections (plan position 09 of issue 5222). Only independent confirmed fixes count: a retry, a repeated comment,
/// a false positive, a failed reply or an open finding adds nothing, and an accepted tradeoff counts against the correction.
/// </summary>
[SuppressMessage("Meziantou.Analyzer", "MA0182:Internal type is apparently never used", Justification = "The correction ingest calls it; the review receipt that feeds it lands with plan position 03.")]
internal static class CorrectionGroups
{
    /// <summary>The fewest independent confirmed fixes that nominate a correction.</summary>
    public const int MinSupport = 2;

    /// <summary>Groups the outcomes.</summary>
    /// <param name="outcomes">The outcomes, in any order.</param>
    /// <returns>One candidate per target and normalized title, ordered by target then title.</returns>
    public static IReadOnlyList<CorrectionCandidate> Group(IEnumerable<CorrectionOutcome> outcomes) =>
        throw new NotSupportedException("red: group outcomes by target and title");
}
