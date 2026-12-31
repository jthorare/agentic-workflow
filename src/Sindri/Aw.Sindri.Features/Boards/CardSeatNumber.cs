using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The seat's number (issue 5696; docs/teams/linux/seams.md section 2): how many agents Sindri has started for the card, 0 for none. It is counted at the
/// read and stored nowhere. A card keeps its links and a launch that started stays started, so the number never falls.
/// </summary>
internal static class CardSeatNumber
{
    internal static async ValueTask<Result<long>> Of(IBoardViewReader views, BoardCardDetail card, CancellationToken cancellationToken)
    {
        var launches = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (launches.IsError)
        {
            return launches.Error;
        }

        // why: a start that failed brought no agent, so the same press may be sent again with the number it had
        var linked = CardSessionLinks.Of(card);
        return launches.Value.LongCount(l => l.StartedProcess && CardSessionLinks.Names(l, linked));
    }
}
