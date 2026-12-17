using System.Diagnostics.CodeAnalysis;
using Aw.Kernel;

namespace Aw.Sindri.Core.Evolve;

/// <summary>
/// One correction pass: group a bounded page of outcomes, save each nomination through the proposal store, then move the cursor.
/// The cursor moves last, so a crash between the two replays the page, and the store's merge and rejection rules keep the replay harmless.
/// </summary>
[SuppressMessage("Meziantou.Analyzer", "MA0182:Internal type is apparently never used", Justification = "The evolution service calls it once plan position 04 lands; until then only the tests do.")]
internal sealed class CorrectionIngest(IProposalStore store, ICorrectionCursor cursor)
{
    /// <summary>The origin recorded on every proposal this pass saves.</summary>
    public const string Origin = "service:corrections";

    /// <summary>Runs one pass.</summary>
    /// <param name="page">The outcomes after the cursor, oldest first, already bounded by the reader.</param>
    /// <param name="cancellationToken">Cancels the pass.</param>
    /// <returns>What the pass did, or the first error; the cursor is unchanged on any error.</returns>
    public ValueTask<Result<CorrectionIngested>> Run(IReadOnlyList<CorrectionOutcome> page, CancellationToken cancellationToken)
    {
        _ = (store, cursor, page, cancellationToken);
        throw new NotSupportedException("red: save nominations, then advance the cursor");
    }
}
