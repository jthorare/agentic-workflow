using System.Collections.Frozen;
using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Whether a launch is a card's own agent. Its conversation is every launch that shares a session id with it, so a resume counts. The card's agent is the conversation
/// that a session link of the card names, that a run of the card started, or that holds a launch made from the card itself (<see cref="CardFirstLook.Id"/>).
/// A session Sindri didn't launch sends no launch, so nothing here can name it; 'session bind' writes no card link.
/// </summary>
internal static class CardOwnAgent
{
    internal static async ValueTask<Result<bool>> Is(IViewReader views, BoardCardDetail card, LaunchId launch, CancellationToken cancellationToken)
    {
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        var runs = await CardRunIndex.Fresh(views, cancellationToken).ConfigureAwait(false);
        if (listed.IsError || runs.IsError)
        {
            return listed.IsError ? listed.Error : runs.Error;
        }

        var linked = CardSessionLinks.Of(card);
        var started = runs.Value.Of(card.Card.Id.Value).Select(static r => r.Id.Value).ToFrozenSet(StringComparer.Ordinal);
        var fromCard = FromCard(card.Card.Id, listed.Value);
        var sessions = CardReplyTargets.Ids(listed.Value.Where(l => l.Id == launch)).ToFrozenSet(StringComparer.Ordinal);

        // why: the link names the launch's session, so it holds before the launches view has the row
        return linked.Contains(LaunchSessionName.For(launch))
            || listed.Value.Any(l => (l.Id == launch || CardReplyTargets.Ids([l]).Any(sessions.Contains))
                && (fromCard.Contains(l.Id) || CardSessionLinks.Names(l, linked) || (l.Step.Run is { } run && started.Contains(run))));
    }

    // the launches made from the card that exist, counted from its first one
    private static HashSet<LaunchId> FromCard(BoardCardId card, IReadOnlyList<LaunchRow> launches)
    {
        var known = launches.Select(static l => l.Id).ToHashSet();
        var own = new HashSet<LaunchId>();
        for (var attempt = 0; known.Contains(CardFirstLook.Id(card, attempt)); attempt++)
        {
            _ = own.Add(CardFirstLook.Id(card, attempt));
        }

        return own;
    }
}
