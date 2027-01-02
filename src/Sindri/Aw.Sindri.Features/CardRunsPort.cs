using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.CancelWorkflowRun;

namespace Aw.Sindri.Features;

/// <summary>
/// The runs bound to a board card (boards spec REQ-9), for the boards slices, which may not name the cancel slice: the in-flight runs of every workflow, archived ones too, whose
/// trigger names the card (<see cref="CardBoundRun"/>), and the cancel 'sindri wf cancel' runs (<see cref="CancelWorkflowRunService"/>). There is no table of a card's runs: the
/// run rows are the record, so a run a restart brought back is found like any other. One query reads every run in flight across all workflows.
/// </summary>
/// <param name="runs">Every run in flight.</param>
/// <param name="cancel">The cancel slice.</param>
[AwService(AwServiceLifetime.Scoped, typeof(ICardRuns))]
internal sealed class CardRunsPort(IWorkflowRunStore runs, CancelWorkflowRunService cancel) : ICardRuns
{
    public async ValueTask<Result<IReadOnlyList<WorkflowRun>>> Active(BoardCardId card, CancellationToken cancellationToken)
    {
        var flight = await runs.InFlight(cancellationToken).ConfigureAwait(false);
        return flight.IsError
            ? flight.Error
            : Results.Success<IReadOnlyList<WorkflowRun>>([.. flight.Value.Where(r => CardBoundRun.CardOf(r.Trigger) is { } bound && bound == card)]);
    }

    public ValueTask<Result<Unit>> Cancel(WorkflowRunId run, string by, CancellationToken cancellationToken) =>
        Send(new CancelWorkflowRunRequest(run, by), cancellationToken);

    public ValueTask<Result<Unit>> CancelQueued(WorkflowRunId run, string by, CancellationToken cancellationToken) =>
        Send(new CancelWorkflowRunRequest(run, by) { QueuedOnly = true }, cancellationToken);

    private async ValueTask<Result<Unit>> Send(CancelWorkflowRunRequest request, CancellationToken cancellationToken)
    {
        var cancelled = await cancel.Handle(request, cancellationToken).ConfigureAwait(false);
        // why: a run that ended on its own between the read and the cancel is as stopped as a cancelled one
        return cancelled.IsError && !string.Equals(cancelled.Error.Code, SindriErrors.GraphRunEnded.Code, StringComparison.Ordinal) ? cancelled.Error : Unit.Value;
    }
}
