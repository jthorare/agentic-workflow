using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.CancelWorkflowRun;

namespace Aw.Sindri.Features;

/// <summary>
/// The runs bound to a board card (boards spec REQ-9), for the boards slices, which may not name the cancel slice: the in-flight runs of every workflow, archived ones too, whose
/// trigger names the card (<see cref="CardBoundRun"/>), and the cancel 'sindri wf cancel' runs (<see cref="CancelWorkflowRunService"/>). There is no table of a card's runs: the
/// run rows are the record, so a run a restart brought back is found like any other. A workflow has a handful of runs in flight, and this runs on an owner's click and a
/// five-minute tick.
/// </summary>
/// <param name="workflows">Every workflow.</param>
/// <param name="runs">Their runs in flight.</param>
/// <param name="cancel">The cancel slice.</param>
internal sealed class CardRunsPort(IWorkflowStore workflows, IWorkflowRunStore runs, CancelWorkflowRunService cancel) : ICardRuns
{
    public async ValueTask<Result<IReadOnlyList<WorkflowRun>>> Active(BoardCardId card, CancellationToken cancellationToken)
    {
        var listed = await workflows.List(includeArchived: true, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var found = new List<WorkflowRun>();
        foreach (var workflow in listed.Value)
        {
            var flight = await runs.InFlight(workflow.Id, cancellationToken).ConfigureAwait(false);
            if (flight.IsError)
            {
                return flight.Error;
            }

            found.AddRange(flight.Value.Where(r => CardBoundRun.CardOf(r.Trigger) is { } bound && bound == card));
        }

        return found;
    }

    public async ValueTask<Result<Unit>> Cancel(WorkflowRunId run, string by, CancellationToken cancellationToken)
    {
        var cancelled = await cancel.Handle(new CancelWorkflowRunRequest(run, by), cancellationToken).ConfigureAwait(false);
        // why: a run that ended on its own between the read and the cancel is as stopped as a cancelled one
        return cancelled.IsError && !string.Equals(cancelled.Error.Code, SindriErrors.GraphRunEnded.Code, StringComparison.Ordinal) ? cancelled.Error : Unit.Value;
    }
}
