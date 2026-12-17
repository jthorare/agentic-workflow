using Aw.Kernel;

namespace Aw.Sindri.Core.Evolve;

/// <summary>The local, private log of review outcomes the correction miner reads: normalized titles and opaque refs, never turn text or a finding's body.</summary>
internal interface ICorrectionLog
{
    /// <summary>Reads the next page of outcomes.</summary>
    /// <param name="sequence">The cursor: only outcomes after it.</param>
    /// <param name="max">The most outcomes to return.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The outcomes, oldest first.</returns>
    public ValueTask<Result<IReadOnlyList<CorrectionOutcome>>> After(long sequence, int max, CancellationToken cancellationToken);

    /// <summary>Reads every logged outcome of the given corrections, so support counts across passes, not per page.</summary>
    /// <param name="keys">The corrections, as target and <see cref="ProposalTitles.Normalized"/> title.</param>
    /// <param name="upTo">The last sequence to include.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The outcomes, oldest first.</returns>
    public ValueTask<Result<IReadOnlyList<CorrectionOutcome>>> For(IReadOnlyList<(string Target, string Title)> keys, long upTo, CancellationToken cancellationToken);
}
