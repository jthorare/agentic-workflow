using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Loads workflow node runs, revision specs, and live launch heartbeats for <see cref="CardRuns"/> without bloating <see cref="GetBoardsService"/>'s constructor.</summary>
/// <param name="liveness">In-memory launch heartbeats for active session liveness timestamps, when wired.</param>
/// <param name="workflowRuns">Workflow node-run store for live step progress, when wired.</param>
/// <param name="workflows">Workflow revision store for step titles and pending steps, when wired.</param>
/// <param name="clock">The time elapsed steps are measured against.</param>
/// <param name="asks">Which steps wait on an answer; null reads none as waiting.</param>
/// <param name="runs">The kept runs of each card; null lists the workflow-runs view on every read.</param>
/// <param name="seats">Which steps wait for their card's agent; null says none.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class CardRunProgressReader(
    LaunchLiveness? liveness = null,
    IWorkflowRunStore? workflowRuns = null,
    IWorkflowStore? workflows = null,
    TimeProvider? clock = null,
    QuestionAsks? asks = null,
    CardRunIndex? runs = null,
    CardStepSeats? seats = null)
{
    internal CardStepSeats? Seats { get; } = seats;

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    internal DateTimeOffset Now => _clock.GetUtcNow();

    internal LaunchLiveness? Liveness { get; } = liveness;

    internal CardRunIndex? Runs { get; } = runs;

    // why: a run that waits for its turn has no 'workflow.run.started' event yet, so the runs view doesn't hold it (issue 6927)
    internal async ValueTask<Result<IReadOnlyList<WorkflowRunRow>>> Waiting(CancellationToken cancellationToken)
    {
        if (workflowRuns is null)
        {
            return Results.Success<IReadOnlyList<WorkflowRunRow>>([]);
        }

        var flight = await workflowRuns.InFlight(cancellationToken).ConfigureAwait(false);
        return flight.IsError
            ? flight.Error
            : Results.Success<IReadOnlyList<WorkflowRunRow>>([.. flight.Value
                .Where(static r => r.Status == WorkflowRunStatus.Queued && !string.Equals(r.Mode, WorkflowRunMode.Test, StringComparison.Ordinal))
                .Select(static r => new WorkflowRunRow(r.Id, r.WorkflowId, r.Revision, r.Trigger, RunWords.Of(r.Status), Error: null, r.StartedAt, EndedAt: null, LastNodeId: null, r.ItemId, Sequence: 0, r.Mode))]);
    }

    internal async ValueTask<CardRunStepLookup> Load(IEnumerable<WorkflowRunRow> runs, CancellationToken cancellationToken)
    {
        var nodeRunsByRun = new Dictionary<string, IReadOnlyList<NodeRun>>(StringComparer.Ordinal);
        var specsByRevision = new Dictionary<(WorkflowId Workflow, int Revision), GraphSpec?>();
        var lookup = new CardRunStepLookup(nodeRunsByRun, specsByRevision);
        if (workflowRuns is null && workflows is null)
        {
            return lookup;
        }

        foreach (var run in runs)
        {
            await LoadRun(run, nodeRunsByRun, specsByRevision, cancellationToken).ConfigureAwait(false);
            await MarkAsking(run, lookup, cancellationToken).ConfigureAwait(false);
        }

        return lookup;
    }

    private async ValueTask LoadRun(
        WorkflowRunRow run,
        Dictionary<string, IReadOnlyList<NodeRun>> nodeRunsByRun,
        Dictionary<(WorkflowId Workflow, int Revision), GraphSpec?> specsByRevision,
        CancellationToken cancellationToken)
    {
        if (workflowRuns is not null && !nodeRunsByRun.ContainsKey(run.Id.Value))
        {
            var nodes = await workflowRuns.NodeRuns(run.Id, cancellationToken).ConfigureAwait(false);
            nodeRunsByRun[run.Id.Value] = nodes.IsError ? [] : nodes.Value;
        }

        if (workflows is not null && !specsByRevision.ContainsKey((run.WorkflowId, run.Revision)))
        {
            var revision = await workflows.GetRevision(run.WorkflowId, run.Revision, cancellationToken).ConfigureAwait(false);
            specsByRevision[(run.WorkflowId, run.Revision)] = revision.IsError ? null : revision.Value.Spec;
        }
    }

    // why: an asking step stays 'running' in the stored rows; only the ledger's open question says it waits (issue 5865). A failed read marks nothing, as the other reads here.
    private async ValueTask MarkAsking(WorkflowRunRow run, CardRunStepLookup lookup, CancellationToken cancellationToken)
    {
        if (asks is null || run.Status != RunWords.Of(WorkflowRunStatus.Running) || !lookup.NodeRunsByRun.TryGetValue(run.Id.Value, out var rows))
        {
            return;
        }

        var marked = new List<NodeRun>(rows.Count);
        foreach (var row in rows)
        {
            var question = row.Status == NodeRunStatus.Running ? await OpenQuestion(run.Id, row, cancellationToken).ConfigureAwait(false) : null;
            marked.Add(question is null ? row : row with { Status = NodeRunStatus.Waiting });
            if (question is not null)
            {
                _ = lookup.Questions.TryAdd(run.Id.Value, question);
            }
        }

        lookup.NodeRunsByRun[run.Id.Value] = marked;
    }

    private async ValueTask<string?> OpenQuestion(WorkflowRunId run, NodeRun row, CancellationToken cancellationToken)
    {
        var answer = new GraphAnswer(run, row.NodeId, Text: null, Choice: null, By: string.Empty) { Item = row.ItemIndex > 0 ? row.ItemIndex : null };
        var open = await asks!.Open(answer, cancellationToken).ConfigureAwait(false);   // why: only MarkAsking calls this, after its null check
        return open.IsError ? null : open.Value?.Payload.Question;
    }
}
