using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Features.Boards;

/// <summary>Reads what a press on Merge would merge, for the question the app asks first. It changes nothing.</summary>
internal sealed class GetCardMergeService(IBoardCards cards, IPullRequests pulls, IReviewReceipts receipts) : IService<GetCardMergeRequest, GetCardMergeResponse>
{
    public async ValueTask<Result<GetCardMergeResponse>> Handle(GetCardMergeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!BoardCardId.TryFrom(request.Card, out var card))
        {
            return SindriErrors.InvalidInput.With("That is no card");
        }

        var read = await cards.Get(card, cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value is not { } detail)
        {
            return read.IsError ? read.Error : SindriErrors.CardNotFound.With($"No card {card.Value}");
        }

        var look = new CardMergeLook(pulls, receipts);
        var found = await look.Find(detail, head: null, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var pull = found.Value;
        var clear = await look.Clear(pull, cancellationToken).ConfigureAwait(false);
        return new GetCardMergeResponse(pull.Pr, pull.View.HeadSha, clear.IsError ? null : clear.Value, clear.IsError ? clear.Error.Message : null, pull.View.Checks.State.ToString());
    }
}
