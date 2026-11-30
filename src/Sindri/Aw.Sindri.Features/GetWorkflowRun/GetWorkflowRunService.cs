using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Failures;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.GetWorkflowRun;

/// <summary>One run with its node runs; an unknown run is SND-GRAPH-101. A node payload the store cut short comes back as text; the node's Truncated flag says its output was cut.</summary>
/// <param name="runs">The runs and node runs.</param>
/// <param name="workflows">The revision the run walked: it gives the order the node runs are served in (graph order, #3307) and says which nodes are 'run_agent' nodes.</param>
/// <param name="files">The per-launch files: the held marker says whether a person holds an agent node, when the run can't be asked.</param>
/// <param name="control">Asks the run's workflow which agent node it waits on and whether it is held: the same query a takeover flips, so a read right after one is current.</param>
/// <param name="budgets">The profile's token budget, shown for a run from before its budget was kept and whose spec sets none (#3805); null shows none.</param>
/// <param name="frozen">The budget the run started with (#4550); null, or a run that has none kept, falls back to the spec's and the profile's.</param>
internal sealed class GetWorkflowRunService(IWorkflowRunStore runs, IWorkflowStore workflows, ILaunchFiles files, IAgentNodeControl control, IRunBudgetSource? budgets = null, IFrozenRunBudgets? frozen = null) : IService<GetWorkflowRunRequest, GetWorkflowRunResponse>
{
    private const string CodeHead = "SND-";
    private const string OverBudgetCode = "SND-GRAPH-135: ";

    public async ValueTask<Result<GetWorkflowRunResponse>> Handle(GetWorkflowRunRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var run = await runs.Get(request.Run, cancellationToken).ConfigureAwait(false);
        if (run.IsError)
        {
            return run.Error;
        }

        var nodes = await runs.NodeRuns(request.Run, cancellationToken).ConfigureAwait(false);
        if (nodes.IsError)
        {
            return nodes.Error;
        }

        var found = run.Value;
        var revision = await workflows.GetRevision(found.WorkflowId, found.Revision, cancellationToken).ConfigureAwait(false);
        var spec = revision.IsError ? null : revision.Value.Spec;
        var agentNodes = await AgentNodes(found, spec, nodes.Value, cancellationToken).ConfigureAwait(false);
        var titles = StepTitles(spec, nodes.Value);
        var tokens = await Tokens(found, spec, nodes.Value, cancellationToken).ConfigureAwait(false);
        var slug = WorkflowSlug.From(found.Id.Value[..found.Id.Value.IndexOf('@', StringComparison.Ordinal)]);
        return new GetWorkflowRunResponse(found.Id, slug, found.Revision, RunText.Of(found.Status), RunText.Json(found.Trigger), RunOrder.Outputs(spec, RunText.Json(found.Outputs)), found.Error, found.ItemId, found.StartedAt, found.EndedAt,
            [.. RunOrder.Of(spec, nodes.Value).Select(n => View(n, agentNodes, titles))],
            tokens)
        {
            TriggerKind = RunWords.TriggerWord(found.Trigger),
        };
    }

    // One node row as the run page shows it; Seconds is null while the row has not ended or when it was written before node times (#3683).
    private static NodeRunView View(NodeRun n, AgentRows agentNodes, Dictionary<NodeId, string> titles) =>
        new(n.NodeId, n.ItemIndex, RunText.Of(n.Status), RunText.Json(n.Input), RunText.Json(n.Output), n.Truncated, n.Error, agentNodes.Of(n), n.Raw, Failure(n, titles))
        {
            Seconds = n.StartedAt is { } begun && n.EndedAt is { } end ? (end - begun).TotalSeconds : null,
        };

    // why: the §6.1 sentence names a step by its title, never its node id (#3304); a row the revision can't name keeps only its raw error
    private static StepFailure? Failure(NodeRun row, Dictionary<NodeId, string> titles) =>
        row.Status == NodeRunStatus.Failed && row.Error is { } error && titles.TryGetValue(row.NodeId, out var title) ? StepFailures.Describe(title, error, row.Raw) : null;

    // The title of each node of the revision the run walked, built only when a row failed: the node's own title, else its block kind in words ("run_agent" -> "Run agent").
    // A revision the store can't give leaves no title, so the failed rows carry no sentence and the read still answers.
    private static Dictionary<NodeId, string> StepTitles(GraphSpec? spec, IReadOnlyList<NodeRun> rows) =>
        spec is null || !rows.Any(static r => r.Status == NodeRunStatus.Failed) ? [] : spec.Nodes.ToDictionary(static n => n.Id, StepTitle.Of);

    // #3805: what the run's node runs used, and its budget: the one the run started with (#4550), else (a run from before it was kept) the spec's, else the profile's as it is now
    private async ValueTask<RunTokens> Tokens(WorkflowRun run, GraphSpec? spec, IReadOnlyList<NodeRun> rows, CancellationToken cancellationToken)
    {
        var read = frozen is null ? null : await frozen.Frozen(run.Id, cancellationToken).ConfigureAwait(false);
        var kept = read is { IsSuccess: true } ? read.Value : null;   // a store that can't answer shows what a run from before the budget was kept shows
        var budget = spec?.Budget?.Tokens ?? await Default(cancellationToken).ConfigureAwait(false);
        if (kept is { } started)
        {
            budget = started > 0 ? started : null;   // 0 is a run that started with no cap
        }

        return new RunTokens(NodeRunUsage.Total(rows), budget, EndedOnItsOwnBudget(run.Error));
    }

    // why: a run's error starts with engine words and a node id ("node 'ask' failed: ", "... failed on item 2: "), and a node id is lowercase, so the first "SND-" starts the run's own code.
    // A run whose called run ended on that run's budget carries SND-GRAPH-135 deeper ("node 'sub' failed: SND-GRAPH-102: the called run ... SND-GRAPH-135: ..."): not its own (#4657)
    private static bool EndedOnItsOwnBudget(string? error)
    {
        var own = error is null ? -1 : error.IndexOf(CodeHead, StringComparison.Ordinal);
        return own >= 0 && string.CompareOrdinal(error, own, OverBudgetCode, 0, OverBudgetCode.Length) == 0;
    }

    private async ValueTask<long?> Default(CancellationToken cancellationToken) => budgets is null ? null : await budgets.DefaultTokens(cancellationToken).ConfigureAwait(false);

    // The agent state of the run's rows. The candidates are the 'run_agent' nodes of the revision the run walked whose row runs now (item 0: a run_agent node runs once). The run's workflow says which
    // one it waits on and whether it is held; when it can't be asked (Temporal down, no workflow), the held marker of the node's launch files answers instead. A revision the store can't give leaves no
    // candidate: the read still answers, with no agent field.
    private async ValueTask<AgentRows> AgentNodes(WorkflowRun run, GraphSpec? spec, IReadOnlyList<NodeRun> rows, CancellationToken cancellationToken)
    {
        if (spec is null || run.Status is not (WorkflowRunStatus.Running or WorkflowRunStatus.Waiting) || !rows.Any(static r => r.Status == NodeRunStatus.Running && r.ItemIndex == 0))
        {
            return AgentRows.None(run.Id);
        }

        var agents = spec.Nodes.Where(static n => string.Equals(n.Type, "run_agent", StringComparison.Ordinal)).Select(static n => n.Id).ToHashSet();
        var asked = await control.Running(run.Id, cancellationToken).ConfigureAwait(false);
        return new AgentRows(run.Id, agents, files, Asked: !asked.IsError, asked.IsError ? null : asked.Value);
    }
}
