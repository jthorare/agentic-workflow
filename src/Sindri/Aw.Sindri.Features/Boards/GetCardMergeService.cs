using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.Boards;

/// <summary>Reads what a press on Merge would merge, for the question the app asks first. It changes nothing.</summary>
[AwQuery]
internal sealed class GetCardMergeService(IBoardCards cards, CardMergeLook look, IApprovedProfile profile) : IService<GetCardMergeRequest, GetCardMergeResponse>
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

        var found = await look.Find(detail, head: null, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var method = await Method(cancellationToken).ConfigureAwait(false);
        if (method.IsError)
        {
            return method.Error;
        }

        var pull = found.Value;
        var clear = await look.Clear(detail, pull, cancellationToken).ConfigureAwait(false);
        return new GetCardMergeResponse(pull.Pr, pull.View.HeadSha, clear.IsError ? null : clear.Value.How, clear.IsError ? clear.Error.Message : null, pull.View.Checks.State.ToString()) { Base = pull.View.Base, Method = method.Value, Reviewer = clear.IsError ? null : clear.Value.Reviewer };
    }

    private async ValueTask<Result<string>> Method(CancellationToken cancellationToken)
    {
        var live = await profile.Latest(cancellationToken).ConfigureAwait(false);
        return live.IsError ? live.Error : MergeCardService.MethodName(live.Value?.Profile.Workflow?.Pr?.MergeMethod);
    }
}
