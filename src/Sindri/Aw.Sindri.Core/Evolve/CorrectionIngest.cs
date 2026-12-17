using System.Diagnostics.CodeAnalysis;
using Aw.Kernel;

namespace Aw.Sindri.Core.Evolve;

/// <summary>
/// One correction pass: read the outcomes after the cursor, regroup each correction they touch over its whole private history, save each nomination through the proposal store, then move the cursor.
/// The cursor moves last, so a crash between the two replays the page, and the store's merge and rejection rules keep the replay harmless.
/// </summary>
[SuppressMessage("Meziantou.Analyzer", "MA0182:Internal type is apparently never used", Justification = "The evolution service calls it once plan position 04 lands; until then only the tests do.")]
internal sealed class CorrectionIngest(IProposalStore store, ICorrectionCursor cursor, ICorrectionLog log)
{
    /// <summary>The origin recorded on every proposal this pass saves.</summary>
    public const string Origin = "service:corrections";

    /// <summary>The most outcomes one pass reads after the cursor.</summary>
    public const int PageSize = 200;

    /// <summary>Runs one pass: the page after the cursor, regrouped with every earlier outcome of the corrections it touches.</summary>
    /// <param name="cancellationToken">Cancels the pass.</param>
    /// <returns>What the pass did, or the first error; the cursor is unchanged on any error.</returns>
    public ValueTask<Result<CorrectionIngested>> Run(CancellationToken cancellationToken)
    {
        _ = (store, cursor, log, cancellationToken);
        throw new NotSupportedException("red: read after the cursor, regroup over the log, save, then advance");
    }
}
