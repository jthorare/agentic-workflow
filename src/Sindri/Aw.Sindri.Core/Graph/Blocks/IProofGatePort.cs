using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>How 'proof_evaluate' reads, and when asked makes, a card's proof.</summary>
public interface IProofGatePort
{
    /// <summary>Says whether the card is proven at a commit.</summary>
    /// <param name="card">The card.</param>
    /// <param name="head">The commit, or null for the live head of the card's pull request.</param>
    /// <param name="run">True to run the board's proof command first.</param>
    /// <param name="cancellationToken">Cancels the run and the reads.</param>
    /// <returns>The reading; a command that failed is a reading too. An error when Sindri could not look.</returns>
    public ValueTask<Result<ProofGateReading>> Evaluate(BoardCardId card, string? head, bool run, CancellationToken cancellationToken);
}
