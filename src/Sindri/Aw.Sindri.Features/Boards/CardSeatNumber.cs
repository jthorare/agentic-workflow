using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The seat's number (issue 6030, seam 2): the ledger sequence of the latest change to who can sit there, 0 for none. That change is a start, an end or a
/// revival of one of the card's launches, or a session link in its history. Both come from ledger facts that stay, so it only grows, also over a restart. A
/// launch is the card's when a session link of the history names it, when it belongs to a run of the card, or when it shares a session id with one of those.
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
        var links = card.History.Where(CardSessionLinks.IsLink).ToList();
        var linked = links.Select(static l => CardSessionLinks.Id(l.Target!)).ToHashSet(StringComparer.Ordinal);   // why: IsLink keeps only the lines that name a target
        var ran = runs.Value.Of(card.Card.Id.Value).Select(static r => r.Id.Value).ToHashSet(StringComparer.Ordinal);
        var named = listed.Value.Where(l => CardSessionLinks.Names(l, linked) || (l.Step.Run is { } run && ran.Contains(run))).ToList();
        var talks = named.SelectMany(Talks).ToHashSet(StringComparer.Ordinal);
        var turned = listed.Value.Where(l => named.Contains(l) || Talks(l).Any(talks.Contains)).Select(static l => l.Turned);
        return turned.Concat(links.Select(static l => l.Sequence)).DefaultIfEmpty(0).Max();
    }

    private static IEnumerable<string> Talks(LaunchRow launch) => new[] { launch.SessionId?.Value, launch.ReportedSessionId?.Value }.OfType<string>();
}
