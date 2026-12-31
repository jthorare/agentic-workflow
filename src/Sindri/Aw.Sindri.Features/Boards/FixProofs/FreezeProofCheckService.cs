using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>Keeps a copy of a card's check. An agent writes the check; what it proves is only ever written by <see cref="ProveFixService"/>.</summary>
/// <param name="callers">Who hands it in.</param>
/// <param name="cards">The cards.</param>
/// <param name="store">The checks.</param>
/// <param name="clock">The time.</param>
internal sealed class FreezeProofCheckService(ICallerContextAccessor callers, IBoardCards cards, IProofStore store, TimeProvider clock) : IService<FreezeProofCheckRequest, FreezeProofCheckResponse>
{
    public async ValueTask<Result<FreezeProofCheckResponse>> Handle(FreezeProofCheckRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var caller = BoardCardCalls.Caller(callers, "handing in a check");
        if (caller.IsError)
        {
            return caller.Error;
        }

        if (ProofScript.Problem(request.Script) is { } problem)
        {
            return SindriErrors.ProofCheckInvalid.With(problem);
        }

        var card = await ProofCards.Find(cards, request.Card, cancellationToken).ConfigureAwait(false);
        if (card.IsError)
        {
            return card.Error;
        }

        var check = FrozenProofCheck.Of(card.Value.Id, request.Script, clock.GetUtcNow(), caller.Value.Actor);
        var held = await store.Check(card.Value.Id, cancellationToken).ConfigureAwait(false);
        if (held.IsError)
        {
            return held.Error;
        }

        if (string.Equals(held.Value?.Hash, check.Hash, StringComparison.Ordinal))
        {
            return new FreezeProofCheckResponse(check.Hash, Changed: false);
        }

        var kept = await store.Freeze(check, cancellationToken).ConfigureAwait(false);
        return kept.IsError ? kept.Error : new FreezeProofCheckResponse(check.Hash, Changed: true);
    }
}
