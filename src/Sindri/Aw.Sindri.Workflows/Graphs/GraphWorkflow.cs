using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Infrastructure.Workflows.Scheduling;
using Temporalio.Exceptions;
using Temporalio.Workflows;

namespace Aw.Sindri.Infrastructure.Workflows.Graphs;

/// <summary>
/// The one workflow type that walks any graph spec (issue 2258, PR 6): reads the spec, runs the nodes in topological order (ties by spec order),
/// one activity per block execution, and mirrors every node and the run's end into the ledger. A cancel ends the run 'cancelled'.
/// </summary>
[Workflow("GraphWorkflow")]
internal sealed partial class GraphWorkflow
{
    private static readonly ActivityOptions _write = GraphActivityOptions.Write;
    private static readonly ActivityOptions _detached = GraphActivityOptions.Detached;
    private static readonly ActivityOptions _block = GraphActivityOptions.Block;

    private WorkflowRunId _run;
    private int _agentLaunchAttempts = GraphAgentLoop.DefaultAgentLaunchAttempts;

    /// <summary>Walks the run's spec.</summary>
    /// <param name="input">The run.</param>
    /// <returns>The run's final status.</returns>
    [WorkflowRun]
    public async Task<GraphWorkflowResult> RunAsync(GraphWorkflowInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        // @removeAfter 2027-03-31: Keep the deprecated marker while recorded graph walks still replay.
        Workflow.DeprecatePatch("graph-walk-1");
        // @removeAfter 2027-03-31: Older walks schedule remote activities instead of local ones.
        _local = Workflow.Patched("graph-local-activities-1");
        _run = input.Run;
        _agentLaunchAttempts = input.AgentLaunchAttempts > 0 ? input.AgentLaunchAttempts : GraphAgentLoop.DefaultAgentLaunchAttempts;
        _agents = new GraphAgentLoop(_run, _agentLaunchAttempts) { AskQuota = AskQuota, HistoryLimit = input.HistoryLimit };
        try
        {
            return await StartWalk(input).ConfigureAwait(true);
        }
        catch (Exception e) when (TemporalException.IsCanceledException(e))
        {
            await Cancelled().ConfigureAwait(true);
            throw;
        }
        catch (Exception e) when (GraphFaults.Ends(e))
        {
            // why: a write that ran out of retries or an exception in workflow code would otherwise leave the run 'running' for ever (a workflow-task failure is retried without end) and block its workflow's next run (issue 2999)
            return await Failed(e).ConfigureAwait(true);
        }
    }

    private async Task<GraphWorkflowResult> StartWalk(GraphWorkflowInput input)
    {
        Agents.Restart = state =>
        {
            var steps = _decided.Select(id => new GraphRestoredNode(id.Value, _taken.GetValueOrDefault(id) ?? [])).ToArray();
            var next = input with { Checkpoint = new WalkCheckpoint(state, steps, _tokens, _budget, [.. _answers.Values]) };
            throw Workflow.CreateContinueAsNewException((GraphWorkflow workflow) => workflow.RunAsync(next));
        };
        if (input.Checkpoint is { } saved)
        {
            Agents.Restore(saved.Agents);
            _tokens = saved.Tokens;
            foreach (var answer in saved.Answers)
            {
                _answers[answer.Node] = answer;
            }

            var revision = await Call((GraphRunActivities a) => a.LoadAsync(_run, keep: false), detached: false).ConfigureAwait(true);
            Restore(revision, saved.Decided);
            return await Walk(revision with { Budget = saved.Budget is { } cap ? new Core.Graph.GraphBudget(cap) : null }).ConfigureAwait(true);
        }

        var spec = await Call((GraphRunActivities a) => a.LoadAsync(_run, keep: true), detached: false).ConfigureAwait(true);
        await Call((GraphRunActivities a) => a.BeginAsync(_run), detached: false).ConfigureAwait(true);
        // why: a run replays the activities its history holds; the patch keeps a run started before re-run from a step existed replaying without this call
        // @removeAfter 2027-03-31: Older starts omit the restore command.
        var restored = Workflow.Patched("graph-rerun-1")
            ? await Call((GraphRunActivities a) => a.RestoredAsync(_run), detached: false).ConfigureAwait(true)
            : [];
        Restore(spec, restored);
        return await Walk(spec).ConfigureAwait(true);
    }

    private async Task<GraphWorkflowResult> Failed(Exception e)
    {
        _current = null;
        try
        {
            await Call((GraphRunActivities a) => a.FinishAsync(new GraphFinish(_run, WorkflowRunStatus.Failed, GraphFaults.Reason(e))), detached: true).ConfigureAwait(true);
        }
        catch (Exception finish) when (GraphFaults.Ends(finish))
        {
            // why: the end itself could not be written; failing the workflow closes it in Temporal, so the recovery sweep ends the row
            throw new ApplicationFailureException($"The run could not be ended: {GraphFaults.Reason(finish)}", finish);
        }

        return new GraphWorkflowResult(WorkflowRunStatus.Failed);
    }

    private async Task<bool> AskQuota(Core.Graph.Blocks.QuestionAsk ask)
    {
        var key = ask.Node.Value;
        if (_answers.ContainsKey(key))
        {
            return false;
        }

        _asking = key;
        _choices = ask.Choices;
        _freeText = false;
        try
        {
            await Workflow.ExecuteActivityAsync((AgentNodeActivities a) => a.AskQuotaAsync(ask), GraphActivityOptions.Write).ConfigureAwait(true);
            await Workflow.WaitConditionAsync(() => _answers.ContainsKey(key)).ConfigureAwait(true);
            return string.Equals(_answers[key].Choice ?? _answers[key].Text, "Retry", StringComparison.Ordinal);
        }
        finally
        {
            _asking = null;
        }
    }
}
