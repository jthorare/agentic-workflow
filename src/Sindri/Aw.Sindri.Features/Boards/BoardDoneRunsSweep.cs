using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Marks seen the failed runs a finished card left behind, as part of the 'board-pr-sweep' tick, so Home and Needs you stop asking about work that is done. Only a run that
/// started before the card entered Done counts: a workflow that Done itself started and that failed is news. The run itself and its log stay as they are.
/// </summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class BoardDoneRunsSweep(IBoardViewReader views, IWorkflowRunStore runs, TimeProvider clock)
{
    // why: Home and Needs you show the newest 200 failed runs, so an older one asks nobody anything
    private const int Limit = 200;

    // why: a mark can't be undone, so a card dropped in Done by mistake has an hour to go back
    private static readonly TimeSpan _settled = TimeSpan.FromHours(1);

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

        var byCard = failed.Value.ToLookup(static r => CardBoundRun.CardOf(r.Trigger));
        var seen = 0;
        foreach (var card in cards.Value.Where(c => BoardDoneColumn.Is(c.Column) && byCard.Contains(c.Id)))
        {
            var marked = await Mark(card, byCard[card.Id], cancellationToken).ConfigureAwait(false);
            if (marked.IsError)
            {
                return marked.Error;
            }

            seen += marked.Value;
        }

        return seen;
    }

    private async ValueTask<Result<int>> Mark(BoardCardRow card, IEnumerable<WorkflowRun> failed, CancellationToken cancellationToken)
    {
        var done = await BoardDoneColumn.Since(card, views, cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        if (done.IsError || done.Value is not { } since || now - since < _settled)
        {
            return done.IsError ? done.Error : 0;
        }

        var seen = 0;
        foreach (var run in failed.Where(r => r.StartedAt < since))
        {
            var marked = await runs.MarkSeen(run.Id, now, cancellationToken).ConfigureAwait(false);
            if (marked.IsError)
            {
                return marked.Error;
            }

            seen++;
        }

        return seen;
    }
}
