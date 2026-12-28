using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The cards whose agents were at work when many agents ended at once (issue 7063). Left out: a finished or merged card, a card that is hands-off or off its board, an agent that can't
/// be resumed or comes back only by its own card's button, and one that was asked back before.
/// </summary>
internal sealed class EndedAgentCards(IViewReader views, CardEndedAgents ended, BoardPullReads pulls, ICardWakes wakes, ISessionSnapshot sessions, TimeProvider clock)
{
    /// <summary>The groups with a card to bring back, newest first.</summary>
    internal async ValueTask<Result<IReadOnlyList<EndedAgentGroup>>> Read(CancellationToken cancellationToken)
    {
        var launches = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (launches.IsError)
        {
            return launches.Error;
        }

        var groups = AgentsEndedTogether.Of(launches.Value, clock.GetUtcNow());
        if (groups.Count == 0)
        {
            return Array.Empty<EndedAgentGroup>();
        }

        var cards = await Resumable(cancellationToken).ConfigureAwait(false);
        if (cards.IsError)
        {
            return cards.Error;
        }

        return groups.Select(g => new EndedAgentGroup(g, [.. cards.Value.Where(c => g.Launches.Any(l => l.Id == c.Launch))])).Where(static g => g.Cards.Count > 0).ToList();
    }

    /// <summary>The id of the one message that asks this launch's agent back, so a second press sends nothing.</summary>
    internal static string Request(LaunchId launch) => new Guid(SHA256.HashData(Encoding.UTF8.GetBytes("together:" + launch.Value)).AsSpan(0, 16)).ToString("D");

    private async ValueTask<Result<List<EndedAgentCard>>> Resumable(CancellationToken cancellationToken)
    {
        var open = await Open(cancellationToken).ConfigureAwait(false);
        if (open.IsError)
        {
            return open.Error;
        }

        var launched = await CardLaunches.Read(views, open.Value, sessions.Current, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (launched.IsError)
        {
            return launched.Error;
        }

        var resumable = await ended.Of(views, open.Value, launched.Value, cancellationToken).ConfigureAwait(false);
        if (resumable.IsError)
        {
            return resumable.Error;
        }

        var found = new List<EndedAgentCard>();
        foreach (var card in open.Value.Where(c => resumable.Value.TryGetValue(c.Id, out var refusal) && refusal is null))
        {
            if (ended.Resumes(launched.Value, card.Id) is { } last && CardAgents.ComesBackUnasked(last.Target.Value))
            {
                var asked = await Asked(card.Id, last.Id, cancellationToken).ConfigureAwait(false);
                if (asked.IsError)
                {
                    return asked.Error;
                }

                found.AddRange(asked.Value ? [] : [new EndedAgentCard(card.Id, card.Title, last.Id)]);
            }
        }

        return found;
    }

    // the cards that are not finished, on a board that is there
    private async ValueTask<Result<List<BoardCardRow>>> Open(CancellationToken cancellationToken)
    {
        var boards = await views.List<BoardRow>(ViewNames.Boards, cancellationToken).ConfigureAwait(false);
        if (boards.IsError)
        {
            return boards.Error;
        }

        var cards = await views.List<BoardCardRow>(ViewNames.BoardCards, cancellationToken).ConfigureAwait(false);
        if (cards.IsError)
        {
            return cards.Error;
        }

        var shown = boards.Value.Where(static b => !b.Archived).ToDictionary(static b => b.Id);
        var open = cards.Value.Where(c => !c.Archived && shown.TryGetValue(c.Board, out var board) && !BoardDoneColumn.Finished(c.Column, board.Columns)).ToList();

        // why: a card moves to Done only some time after the merge, and never on a board with Auto-move off
        var closed = await pulls.Closed([.. open.Select(static c => c.PrimaryPr).OfType<string>().Select(BoardSessionScope.NormalPr).Distinct(StringComparer.Ordinal)], cancellationToken).ConfigureAwait(false);
        return open.Where(c => c.PrimaryPr is not { } pr || !closed.TryGetValue(BoardSessionScope.NormalPr(pr), out var pull) || !pull.Merged).ToList();
    }

    // why: a card with a message that waits already gets its agent back for that one
    private async ValueTask<Result<bool>> Asked(BoardCardId card, LaunchId launch, CancellationToken cancellationToken)
    {
        var before = await wakes.Find(Request(launch), cancellationToken).ConfigureAwait(false);
        if (before.IsError || before.Value is not null)
        {
            return before.IsError ? before.Error : true;
        }

        var waiting = await wakes.Open(card, cancellationToken).ConfigureAwait(false);
        return waiting.IsError ? waiting.Error : waiting.Value.Any(static w => w.State == CardWakeState.Waiting && w.Payload.Length > 0);
    }
}
