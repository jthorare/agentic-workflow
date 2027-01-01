using Aw.Kernel.Registration;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Cancels the automated runs of a hands-off card (boards spec REQ-9): every run in flight whose trigger names the card, through the same cancel 'sindri wf cancel' uses.
/// A cancel that fails does not stop the pass: the other runs are still cancelled, and the answer names the runs that are left. The pass never fails as a whole, because the
/// card is hands-off already when it runs: what it could not do is in the answer, and the next pass (the owner repeating hands-off on, or the 'board-pr-sweep' tick) does it.
/// </summary>
/// <param name="runs">The card's runs and their cancel.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class BoardCardRunStop(ICardRuns runs)
{
    /// <summary>Cancels every run in flight on <paramref name="card"/>.</summary>
    /// <param name="card">The card.</param>
    /// <param name="by">Who cancels, for each run's event.</param>
    /// <param name="cancellationToken">Cancels the pass.</param>
    /// <returns>The runs cancelled and the runs left.</returns>
    public async ValueTask<BoardCardRunsStopped> Stop(BoardCardId card, string by, CancellationToken cancellationToken)
    {
        var active = await runs.Active(card, cancellationToken).ConfigureAwait(false);
        if (active.IsError)
        {
            return new BoardCardRunsStopped([], [], $"{active.Error.Code}: {active.Error.Message}");
        }

        var cancelled = new List<WorkflowRunId>();
        var left = new List<BoardCardRunLeft>();
        // why: cancel queued runs before running ones, so finishing a running run cannot promote a queued run of the same card while this loop runs
        foreach (var run in active.Value.OrderBy(static r => r.Status == WorkflowRunStatus.Queued ? 0 : 1))
        {
            var done = await runs.Cancel(run.Id, by, cancellationToken).ConfigureAwait(false);
            if (done.IsError)
            {
                left.Add(new BoardCardRunLeft(run.Id, done.Error.Code, done.Error.Message));
            }
            else
            {
                cancelled.Add(run.Id);
            }
        }

        return new BoardCardRunsStopped(cancelled, left);
    }
}
