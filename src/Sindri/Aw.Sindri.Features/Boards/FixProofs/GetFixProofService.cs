using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>Reads a card's newest proof and says, new each time, whether it still belongs to the card's commit and check.</summary>
/// <param name="cards">The cards.</param>
/// <param name="store">The checks and proofs.</param>
/// <param name="places">Where the card's work is.</param>
/// <param name="commits">Reads the card's commit.</param>
internal sealed class GetFixProofService(IBoardCards cards, IProofStore store, CardWorkplaces places, IProofCommits commits) : IService<GetFixProofRequest, GetFixProofResponse>
{
    public async ValueTask<Result<GetFixProofResponse>> Handle(GetFixProofRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var card = await ProofCards.Find(cards, request.Card, cancellationToken).ConfigureAwait(false);
        if (card.IsError)
        {
            return card.Error;
        }

        var check = await store.Check(card.Value, cancellationToken).ConfigureAwait(false);
        if (check.IsError)
        {
            return check.Error;
        }

        var newest = await store.Newest(card.Value, cancellationToken).ConfigureAwait(false);
        if (newest.IsError)
        {
            return newest.Error;
        }

        if (newest.Value is not { } proof)
        {
            return new GetFixProofResponse(check.Value?.Hash, Proof: null, Age: null);
        }

        var place = await places.Of(card.Value, cancellationToken).ConfigureAwait(false);
        if (place.IsError)
        {
            return place.Error;
        }

        var head = place.Value is { } found ? await commits.Find(found.Folder, "HEAD", cancellationToken).ConfigureAwait(false) : null;
        return new GetFixProofResponse(check.Value?.Hash, proof, proof.AgeAt(check.Value?.Hash, head));
    }
}
