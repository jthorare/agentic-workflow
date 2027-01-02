using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>Reads a picture of a card's newest proof.</summary>
/// <param name="store">The proofs.</param>
internal sealed class GetProofPictureService(IProofStore store) : IService<GetProofPictureRequest, GetProofPictureResponse>
{
    public async ValueTask<Result<GetProofPictureResponse>> Handle(GetProofPictureRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var card = BoardCardCalls.Card(request.Card);
        if (card.IsError)
        {
            return card.Error;
        }

        ProofSide? side = request.Side switch
        {
            "old" => ProofSide.Old,
            "new" => ProofSide.New,
            _ => null,
        };
        if (side is not { } commit)
        {
            return SindriErrors.ProofNotFound.With("A picture is of the old or the new commit");
        }

        if (request.Key is not null && !ProofVisualRules.IsKey(request.Key))
        {
            return SindriErrors.ProofNotFound.With("No screen has that name");
        }

        var read = request.Key is { } key
            ? await store.Picture(card.Value, commit, key, cancellationToken).ConfigureAwait(false)
            : await store.Picture(card.Value, commit, cancellationToken).ConfigureAwait(false);
        return read.IsError ? read.Error
            : read.Value is { } png ? new GetProofPictureResponse(Convert.ToBase64String(png.Span))
            : SindriErrors.ProofNotFound.With("The card's newest proof has no picture of that commit");
    }
}
