using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Failures;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Rerun;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.GetWorkflowRun;

/// <summary>One run with its node runs; an unknown run is SND-GRAPH-101. A node payload the store cut short comes back as text; the node's Truncated flag says its output was cut.</summary>
/// <param name="runs">The runs and node runs.</param>
/// <param name="workflows">The revision the run walked: it gives the order the node runs are served in (graph order, #3307) and says which nodes are 'run_agent' nodes.</param>
/// <param name="files">The per-launch files: the held marker says whether a person holds an agent node, when the run can't be asked.</param>
/// <param name="control">Asks the run's workflow which agent node it waits on and whether it is held: the same query a takeover flips, so a read right after one is current.</param>
/// <param name="asks">The questions the run's steps wait on; null serves none.</param>
/// <param name="sources">The clock a running step's length is counted by and the views that name the run's card.</param>
/// <param name="frozen">The budget the run started with (#4550); null, or a run that has none kept, shows its spec's budget, else none: never the profile's as it is now (#4657).</param>
internal sealed class GetWorkflowRunService(IWorkflowRunStore runs, IWorkflowStore workflows, ILaunchFiles files, IAgentNodeControl control, IFrozenRunBudgets? frozen = null, QuestionAsks? asks = null, RunReadSources? sources = null) : IService<GetWorkflowRunRequest, GetWorkflowRunResponse>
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
        var restored = await RestoredSteps.Of(runs, found, spec, cancellationToken).ConfigureAwait(false);
        var tokens = await Tokens(found, spec, nodes.Value, cancellationToken).ConfigureAwait(false);
        var slug = WorkflowSlug.From(found.Id.Value[..found.Id.Value.IndexOf('@', StringComparison.Ordinal)]);
        var questions = await Questions(found, nodes.Value, cancellationToken).ConfigureAwait(false);
        if (questions.IsError)
        {
            return questions.Error;
        }

        var now = (sources?.Clock ?? TimeProvider.System).GetUtcNow();
        return new GetWorkflowRunResponse(found.Id, slug, found.Revision, RunText.Of(questions.Value.Count > 0 ? WorkflowRunStatus.Waiting : found.Status), RunText.Json(found.Trigger), RunOrder.Outputs(spec, RunText.Json(found.Outputs)), found.Error, found.ItemId, found.StartedAt, found.EndedAt,
            [.. RunOrder.Of(spec, nodes.Value).Select(n => Asking(StepProgress.Add(View(n, agentNodes, titles, restored), n, now, files), questions.Value.GetValueOrDefault((n.NodeId, n.ItemIndex))))],
            tokens)
        {
            TriggerKind = RunWords.TriggerWord(found.Trigger),
            Subject = await RunSubject.Read(sources?.Views, found.Trigger, cancellationToken).ConfigureAwait(false),
            Mode = found.Mode,
            Outcome = RunOutcomes.Of(spec, nodes.Value),
        };
    }

    // The open question of each row of a run that is still going; only a row that runs or waits can ask one.
    private async ValueTask<Result<Dictionary<(NodeId, int), StepQuestion>>> Questions(WorkflowRun run, IReadOnlyList<NodeRun> rows, CancellationToken cancellationToken)
    {
        var found = new Dictionary<(NodeId, int), StepQuestion>();
        if (asks is null || run.Status is not (WorkflowRunStatus.Running or WorkflowRunStatus.Waiting))
        {
            return found;
        }

        foreach (var row in rows.Where(static r => r.Status is NodeRunStatus.Running or NodeRunStatus.Waiting))
        {
            var answer = new GraphAnswer(run.Id, row.NodeId, Text: null, Choice: null, By: string.Empty) { Item = row.ItemIndex > 0 ? row.ItemIndex : null };
            var asked = await asks.Open(answer, cancellationToken).ConfigureAwait(false);
            if (asked.IsError)
            {
                return asked.Error;
            }

            if (asked.Value is { } open)
            {
                var payload = open.Payload;
                found[(row.NodeId, row.ItemIndex)] = new StepQuestion(payload.Question, payload.Choices, payload.Observed, payload.Recommended, open.Sequence, payload.FreeText);
            }
        }

        return found;
    }

    // One node row as the run page shows it; Seconds is null while the row has not ended or when it was written before node times (#3683).
    // why: a step that waits for the owner's answer is stored as running (only the walk writes its row), and reads as waiting (issue 5895)
    private static NodeRunView Asking(NodeRunView view, StepQuestion? question) =>
        question is null ? view : view with { Status = RunText.Of(NodeRunStatus.Waiting), Question = question };

    private static NodeRunView View(NodeRun n, AgentRows agentNodes, Dictionary<NodeId, string> titles, IReadOnlySet<NodeId> restored) =>
        new(n.NodeId, n.ItemIndex, RunText.Of(n.Status), RunText.Json(n.Input), RunText.Json(n.Output), n.Truncated, n.Error, agentNodes.Of(n), n.Raw, Failure(n, titles))
        {
            Seconds = n.StartedAt is { } begun && n.EndedAt is { } end ? (end - begun).TotalSeconds : null,
            Restored = restored.Contains(n.NodeId),
        };

    // why: the §6.1 sentence names a step by its title, never its node id (#3304); a row the revision can't name keeps only its raw error
    private static StepFailure? Failure(NodeRun row, Dictionary<NodeId, string> titles) =>
        row.Status == NodeRunStatus.Failed && row.Error is { } error && titles.TryGetValue(row.NodeId, out var title) ? StepFailures.Describe(title, error, row.Raw) : null;

    // The title of each node of the revision the run walked, built only when a row failed: the node's own title, else its block kind in words ("run_agent" -> "Run agent").
    // A revision the store can't give leaves no title, so the failed rows carry no sentence and the read still answers.
    private static Dictionary<NodeId, string> StepTitles(GraphSpec? spec, IReadOnlyList<NodeRun> rows) =>
        spec is null || !rows.Any(static r => r.Status == NodeRunStatus.Failed) ? [] : spec.Nodes.ToDictionary(static n => n.Id, StepTitle.Of);

    // #3805: what the run's node runs used, and its budget: the one the run started with (#4550). A run with none kept (started before migration 0025, or not loaded yet) shows the budget
    // of the revision it walked, which does not change, else none: the profile's budget as it is now is not one the run ever had (#4657)
    private async ValueTask<RunTokens> Tokens(WorkflowRun run, GraphSpec? spec, IReadOnlyList<NodeRun> rows, CancellationToken cancellationToken)
    {
        var read = frozen is null ? null : await frozen.Frozen(run.Id, cancellationToken).ConfigureAwait(false);
        var kept = read is { IsSuccess: true } ? read.Value : null;   // a store that can't answer shows what a run from before the budget was kept shows
        var budget = spec?.Budget?.Tokens;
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
