using Aw.Kernel;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary><see cref="IProofGatePort"/> for the engine's singleton blocks: each call runs in a scope of its own.</summary>
/// <param name="inScope">Evaluates in a new scope.</param>
internal sealed class ScopedProofGatePort(Func<BoardCardId, string?, bool, CancellationToken, ValueTask<Result<ProofGateReading>>> inScope) : IProofGatePort
{
    public ValueTask<Result<ProofGateReading>> Evaluate(BoardCardId card, string? head, bool run, CancellationToken cancellationToken) =>
        inScope(card, head, run, cancellationToken);
}
