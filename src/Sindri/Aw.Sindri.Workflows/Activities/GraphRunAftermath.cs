using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>What the start and the finish of a run do beside its own status and events. Every step is best effort: one that fails never makes the start or the finish retry.</summary>
/// <param name="items">Repairs the item links of the run (issue 2588).</param>
/// <param name="boards">Moves the board card of a run that succeeded (Auto-move, issue 5567).</param>
/// <param name="cards">Links a run that names a board card on that card (issue 6294); null links nothing.</param>
/// <param name="answers">Starts the re-run an answer of a run that succeeded asks for (issue 6370); null does nothing.</param>
internal sealed class GraphRunAftermath(GraphRunItemRepair items, GraphRunBoardOutcome boards, IBoardWritePort? cards = null, GraphRunAnswerRerun? answers = null)
{
    /// <summary>Links a live run that has started on the board card its trigger names.</summary>
    /// <param name="run">The run.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Completes when the card has the link or refused it.</returns>
    public async Task AfterStart(WorkflowRun run, CancellationToken cancellationToken)
    {
        // why: every start ends here (the app, the command line, MCP, a board rule, a re-run), and only a run that really starts. A test run writes nothing.
        if (cards is null || !string.Equals(run.Mode, WorkflowRunMode.Live, StringComparison.Ordinal) || CardBoundRun.CardOf(run.Trigger) is not { } card)
        {
            return;
        }

        // a card that refuses (hands-off, removed) is no reason to fail the run; a board rule has linked its run already, and the second link is not recorded
        _ = await cards.LinkCard(new BoardCardToLink(card, BoardCardLinkKind.Run, run.Id.Value, From: "run start"), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Runs the steps of a run that ended; never throws, except to cancel.</summary>
    /// <param name="run">The run.</param>
    /// <param name="status">The status it ended with.</param>
    /// <param name="cancellationToken">Cancels the steps.</param>
    /// <returns>Completes when every step ended or failed.</returns>
    public async Task AfterFinish(WorkflowRunId run, WorkflowRunStatus status, CancellationToken cancellationToken)
    {
        await items.AfterFinish(run, cancellationToken).ConfigureAwait(false);
        if (status == WorkflowRunStatus.Succeeded)
        {
            await boards.AfterSuccess(run, cancellationToken).ConfigureAwait(false);
            if (answers is not null)
            {
                await answers.AfterSuccess(run, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
