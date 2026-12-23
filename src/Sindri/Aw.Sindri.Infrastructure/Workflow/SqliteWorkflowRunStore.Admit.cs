using Aw.Kernel;
using Aw.Kernel.Data;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Infrastructure.Workflow;

/// <summary>
/// The admission rules, each inside one write: whether a trigger's run starts, queues or is skipped (<see cref="Admit"/>), and whether a queued run may start now.
/// A workflow has one place, held by every run in flight; with the spec's 'maxRuns' it has that many, and a run waiting for a person's answer holds none.
/// </summary>
internal sealed partial class SqliteWorkflowRunStore
{
    public ValueTask<Result<WorkflowRun?>> PromoteOldestQueued(WorkflowId workflow, CancellationToken cancellationToken) =>
        // why: the count and the status change share one write transaction, so two runs ending together cannot take one place twice.
        RecipeSessions.Write(database, async ValueTask<Result<WorkflowRun?>> (session, token) =>
        {
            var inFlight = await RecipeSessions.List(session, new SqlStatement(WorkflowRunSql.LiveInFlight, c => c.Bind("$workflow", workflow.Value)), WorkflowRunMapper.Instance, token).ConfigureAwait(false);
            if (inFlight.IsError)
            {
                return inFlight.Error;
            }

            if (inFlight.Value.FirstOrDefault(static r => r.Status == WorkflowRunStatus.Queued) is not { } oldest)
            {
                return (WorkflowRun?)null;
            }

            var full = await Full(session, oldest, inFlight.Value.Count(static r => r.Status != WorkflowRunStatus.Queued), token).ConfigureAwait(false);
            if (full.IsError || full.Value)
            {
                return full.IsError ? full.Error : (WorkflowRun?)null;
            }

            var moved = await RecipeSessions.Execute(session, new SqlStatement(WorkflowRunSql.FromQueued,
                c => c.Bind("$id", oldest.Id.Value).Bind("$status", RunStatusText.Of(WorkflowRunStatus.Running)).Bind("$outputs", (string?)null).Bind("$error", (string?)null).Bind("$ended", (string?)null)), token).ConfigureAwait(false);
            if (moved.IsError)
            {
                return moved.Error;
            }

            return oldest with { Status = WorkflowRunStatus.Running };
        }, cancellationToken);

    private static async ValueTask<Result<GraphStartKind>> Decide(ISqliteSession session, WorkflowRun run, GraphConcurrency mode, CancellationToken token)
    {
        var noPlace = await NoPlace(session, run, mode, token).ConfigureAwait(false);
        if (noPlace.IsError)
        {
            return noPlace.Error;
        }

        var busy = noPlace.Value;
        if (busy && mode == GraphConcurrency.OnePerWorkflow)
        {
            return GraphStartKind.Skipped;
        }

        var status = busy ? WorkflowRunStatus.Queued : WorkflowRunStatus.Running;
        var inserted = await RecipeSessions.Execute(session, new SqlStatement(WorkflowRunSql.InsertRun,
            c => c.Bind("$id", run.Id.Value).Bind("$workflow", run.WorkflowId.Value).Bind("$revision", run.Revision).Bind("$trigger", run.Trigger)
                .Bind("$status", RunStatusText.Of(status)).Bind("$outputs", run.Outputs).Bind("$error", run.Error)
                .Bind("$item", run.ItemId?.Value).Bind("$at", run.StartedAt).Bind("$mode", run.Mode).Bind("$options", run.TestOptions), $"run {run.Id.Value}"), token).ConfigureAwait(false);
        return inserted.IsError ? inserted.Error : busy ? GraphStartKind.Queued : GraphStartKind.Started;
    }

    // Whether a new run finds every place of its workflow taken.
    private static async ValueTask<Result<bool>> NoPlace(ISqliteSession session, WorkflowRun run, GraphConcurrency mode, CancellationToken token)
    {
        // why: a test run neither waits for a live run nor makes one wait (spec §3.2), so it is never counted against and never queued.
        if (mode == GraphConcurrency.Unlimited || run.Mode == WorkflowRunMode.Test)
        {
            return false;
        }

        var inFlight = await RecipeSessions.List(session, new SqlStatement(WorkflowRunSql.LiveInFlight, c => c.Bind("$workflow", run.WorkflowId.Value)), WorkflowRunMapper.Instance, token).ConfigureAwait(false);

        // why: queued runs are counted too, so a new trigger does not take the place a queued run is about to get
        return inFlight.IsError ? inFlight.Error : await Full(session, run, inFlight.Value.Count, token).ConfigureAwait(false);
    }

    // Whether 'counted' runs of the next run's workflow leave it no place.
    private static async ValueTask<Result<bool>> Full(ISqliteSession session, WorkflowRun next, int counted, CancellationToken token)
    {
        if (counted == 0)
        {
            return false;
        }

        var limit = await RecipeSessions.List(session, new SqlStatement(WorkflowRunSql.MaxRuns, c => c.Bind("$workflow", next.WorkflowId.Value).Bind("$revision", next.Revision)), RunLimitMapper.Instance, token).ConfigureAwait(false);
        if (limit.IsError)
        {
            return limit.Error;
        }

        if (limit.Value.Count == 0 || limit.Value[0].Max is not { } max)
        {
            return true;
        }

        var asking = await RecipeSessions.List(session, new SqlStatement(WorkflowRunSql.Asking, c => c.Bind("$workflow", next.WorkflowId.Value)), RunCountMapper.Instance, token).ConfigureAwait(false);
        if (asking.IsError)
        {
            return asking.Error;
        }

        return counted - asking.Value.Sum() >= max;
    }
}
