using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The seat's number (issue 6030, seam 2): how many agent sessions the card has had, 0 for none. It counts launch rows, which come from ledger facts and
/// are never removed, so it only grows, also over a restart. A launch counts when a session link of the card's history names it, when it belongs to a run
/// of the card, or when it shares a session id with one of those: so a resumed conversation counts again.
/// </summary>
internal static class CardSeatNumber
{
    internal static async ValueTask<Result<long>> Of(IViewReader views, BoardCardDetail card, CancellationToken cancellationToken)
    {
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        var runs = await CardRunIndex.Fresh(views, cancellationToken).ConfigureAwait(false);
        if (listed.IsError || runs.IsError)
        {
            return listed.IsError ? listed.Error : runs.Error;
        }

        // why: the history and not the current links, because a link that moves to another card must not lower the number
        var linked = card.History.Where(CardSessionLinks.IsLink).Select(static l => CardSessionLinks.Id(l.Target!)).ToHashSet(StringComparer.Ordinal);
        var ran = runs.Value.Of(card.Card.Id.Value).Select(static r => r.Id.Value).ToHashSet(StringComparer.Ordinal);
        var named = listed.Value.Where(l => CardSessionLinks.Names(l, linked) || (l.Step.Run is { } run && ran.Contains(run))).ToList();
        var talks = named.SelectMany(Talks).ToHashSet(StringComparer.Ordinal);
        return listed.Value.LongCount(l => named.Contains(l) || Talks(l).Any(talks.Contains));
    }

    private static IEnumerable<string> Talks(LaunchRow launch) => new[] { launch.SessionId?.Value, launch.ReportedSessionId?.Value }.OfType<string>();
}
