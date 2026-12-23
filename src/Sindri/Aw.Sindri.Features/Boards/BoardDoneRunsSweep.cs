using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Marks seen the failed runs a finished card left behind, as part of the 'board-pr-sweep' tick, so Home and Needs you stop asking about work that is done. A run that
/// failed after the card's last change stays: nobody has seen that one. The run itself and its log stay as they are.
/// </summary>
internal sealed class BoardDoneRunsSweep(IViewReader views, IWorkflowRunStore runs, TimeProvider clock)
{
    // why: Home and Needs you show the newest 200 failed runs, so an older one asks nobody anything
    private const int Limit = 200;

    public async ValueTask<Result<int>> Run(CancellationToken cancellationToken)
    {
        var failed = await runs.FailedUnseen(Limit, cancellationToken).ConfigureAwait(false);
        if (failed.IsError)
        {
            return failed.Error;
        }

        var cards = await views.List<BoardCardRow>(ViewNames.BoardCards, cancellationToken).ConfigureAwait(false);
        if (cards.IsError)
        {
            return cards.Error;
        }

        var doneSince = cards.Value.Where(static c => BoardDoneColumn.Is(c.Column)).ToDictionary(static c => c.Id, static c => c.UpdatedAt);
        var seen = 0;
        foreach (var run in failed.Value)
        {
            if (CardBoundRun.CardOf(run.Trigger) is not { } card || !doneSince.TryGetValue(card, out var since) || (run.EndedAt ?? run.StartedAt) > since)
            {
                continue;
            }

            var marked = await runs.MarkSeen(run.Id, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
            if (marked.IsError)
            {
                return marked.Error;
            }

            seen++;
        }

        return seen;
    }
}
