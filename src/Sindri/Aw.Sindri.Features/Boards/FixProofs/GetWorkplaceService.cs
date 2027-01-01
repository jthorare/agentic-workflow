using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>Tells the app which worktree "Try it" starts (issue 7611), by the lookup the card's proof uses.</summary>
/// <param name="places">Where the work is.</param>
internal sealed class GetWorkplaceService(CardWorkplaces places) : IService<GetWorkplaceRequest, GetWorkplaceResponse>
{
    public async ValueTask<Result<GetWorkplaceResponse>> Handle(GetWorkplaceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        BoardCardId? card = BoardCardId.TryFrom(request.Card ?? string.Empty, out var id) ? id : null;
        var place = await places.Of(card, request.Pr, request.Sessions, cancellationToken).ConfigureAwait(false);
        return place.IsError ? place.Error : new GetWorkplaceResponse(place.Value?.Repo, place.Value?.Folder);
    }
}
