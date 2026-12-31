using Aw.Kernel;
using Aw.Sindri.Contracts.Workflows;
using Aw.Sindri.Ui.Api.Workflows;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The workflow reads of the fake (#2258 PR 8a): each answers the API's goldens, the same text the handler serves.</summary>
internal sealed partial class FakeSindriApi
{
    private int _workflowsCalls;
    private int _allWorkflowsCalls;
    private int _workflowCalls;
    private int _workflowNewestCalls;
    private int _workflowAtCalls;
    private int _workflowRunsCalls;
    private readonly List<(string Slug, string Before)> _workflowRunsPages = [];
    private int _workflowRunCalls;
    private readonly List<string> _startedWorkflows = [];
    private readonly List<(string Slug, string? Payload)> _startedWorkflowPayloads = [];
    private readonly List<string> _cancelledWorkflowRuns = [];
    private readonly List<string> _seenWorkflowRuns = [];
    private readonly List<string> _agentNodeControls = [];

    private readonly List<string> _activatedWorkflows = [];
    private readonly List<string> _pausedWorkflows = [];
    private readonly List<string> _deletedWorkflows = [];
    private readonly List<AppliedOps> _appliedOps = [];
    private readonly List<string> _validatedWorkflows = [];
    private readonly List<int?> _validatedRevisions = [];
    private readonly List<(string Slug, string Template)> _createdWorkflows = [];

    /// <summary>POST /sindri/workflows/{slug}/runs's answer: the started body by default (a refusal golden, such as workflows-slug-runs/not-active, to test a refusal).</summary>
    public RouteAnswer StartWorkflowRunAnswer { get; set; } = RouteAnswer.UiScenarios("workflows-slug-runs", "started");

    /// <summary>POST /sindri/workflow-runs/{run}/cancel's answer: the cancelled body by default.</summary>
    public RouteAnswer CancelWorkflowRunAnswer { get; set; } = RouteAnswer.UiScenarios("workflow-runs-run-cancel", "cancelled");

    /// <summary>Holds POST /sindri/workflow-runs/{run}/cancel until a test releases it (the call is recorded first).</summary>
    public TaskCompletionSource? CancelWorkflowRunGate { get; set; }

    /// <summary>POST /sindri/workflow-runs/{run}/seen's answer: the marked body by default (a ProblemDetails to test a failed mark).</summary>
    public RouteAnswer MarkWorkflowRunSeenAnswer { get; set; } = RouteAnswer.Api("workflow-runs-run-seen", "marked");

    /// <summary>Every run a seen mark was sent for, in order.</summary>
    public IReadOnlyList<string> SeenWorkflowRuns { get { lock (_gate) { return [.. _seenWorkflowRuns]; } } }

    /// <summary>POST .../takeover's answer: taken_over by default.</summary>
    public RouteAnswer TakeOverAgentNodeAnswer { get; set; } = RouteAnswer.Api("workflow-runs-run-nodes-node-takeover", "taken-over");

    /// <summary>POST .../handback's answer: waiting by default.</summary>
    public RouteAnswer HandBackAgentNodeAnswer { get; set; } = RouteAnswer.Api("workflow-runs-run-nodes-node-handback", "handed-back");

    /// <summary>When set, a take over or hand back waits for it before it answers.</summary>
    public TaskCompletionSource? AgentNodeControlGate { get; set; }

    /// <summary>Every take over and hand back sent, in order, as "takeover|handback &lt;run&gt; &lt;node&gt; &lt;item&gt;".</summary>
    public IReadOnlyList<string> AgentNodeControls { get { lock (_gate) { return [.. _agentNodeControls]; } } }

    /// <summary>When set, the next Run now waits for it before it answers.</summary>
    public TaskCompletionSource? StartWorkflowRunGate { get; set; }

    /// <summary>Every workflow a run was started for, in order.</summary>
    public IReadOnlyList<string> StartedWorkflows { get { lock (_gate) { return [.. _startedWorkflows]; } } }

    /// <summary>Every workflow run started with its payload JSON (or null), in order.</summary>
    public IReadOnlyList<(string Slug, string? Payload)> StartedWorkflowPayloads { get { lock (_gate) { return [.. _startedWorkflowPayloads]; } } }

    /// <summary>Every run a cancel was sent for, in order.</summary>
    public IReadOnlyList<string> CancelledWorkflowRuns { get { lock (_gate) { return [.. _cancelledWorkflowRuns]; } } }

    /// <summary>GET /sindri/workflows's answer: the two-workflow golden by default.</summary>
    public RouteAnswer WorkflowsAnswer { get; set; } = RouteAnswer.Api("workflows", "list-two");

    /// <summary>GET /sindri/workflows/{slug}'s answer per slug; a slug not here answers the SND-GRAPH-008 golden.</summary>
    public Dictionary<string, RouteAnswer> WorkflowAnswers { get; } = new(StringComparer.Ordinal);

    /// <summary>GET /sindri/workflows/{slug}/runs's answer per slug; a slug not here answers the SND-GRAPH-008 golden.</summary>
    public Dictionary<string, RouteAnswer> WorkflowRunsAnswers { get; } = new(StringComparer.Ordinal);

    /// <summary>GET /sindri/workflows/{slug}/runs?before=ID's answer for a slug and the run id the page starts after (#3305, #4557); null, or a null answer, serves the SND-GRAPH-008 golden.</summary>
    public Func<string, string, RouteAnswer?>? WorkflowRunsPageAnswer { get; set; }

    /// <summary>When set, a page read past the newest waits for it before answering (a test holds Show older runs in flight).</summary>
    public TaskCompletionSource? WorkflowRunsPageGate { get; set; }

    /// <summary>Every page read past the newest, in order: the slug and the run id sent as before.</summary>
    public IReadOnlyList<(string Slug, string Before)> WorkflowRunsPages { get { lock (_gate) { return [.. _workflowRunsPages]; } } }

    /// <summary>GET /sindri/workflow-runs/{run}'s answer per run id; an id not here answers the SND-GRAPH-101 golden.</summary>
    public Dictionary<string, RouteAnswer> WorkflowRunAnswers { get; } = new(StringComparer.Ordinal);

    private readonly List<string> _stepMessageCalls = [];

    /// <summary>GET /sindri/workflow-runs/{run}/last-message's answer per "&lt;run&gt;", or per "&lt;run&gt; &lt;node&gt; &lt;item&gt;" for a named step; one not here answers the unrecorded golden.</summary>
    public Dictionary<string, RouteAnswer> StepMessageAnswers { get; } = new(StringComparer.Ordinal);

    /// <summary>When set, the read of a step's message waits for it.</summary>
    public TaskCompletionSource? StepMessageGate { get; set; }

    /// <summary>Every read of a step's message, in order, keyed like <see cref="StepMessageAnswers"/>.</summary>
    public IReadOnlyList<string> StepMessageCalls { get { lock (_gate) { return [.. _stepMessageCalls]; } } }

    /// <summary>When set, the list read waits for it before answering (a test holds the read in flight); unset by default, so the read answers at once.</summary>
    public TaskCompletionSource? WorkflowsGate { get; set; }

    /// <summary>Per slug, a gate the workflow read and the runs read wait for before answering; a slug not here answers at once.</summary>
    public Dictionary<string, TaskCompletionSource> WorkflowGates { get; } = new(StringComparer.Ordinal);

    /// <summary>Per run id, a gate the run read waits for before answering; an id not here answers at once.</summary>
    public Dictionary<string, TaskCompletionSource> WorkflowRunGates { get; } = new(StringComparer.Ordinal);

    /// <summary>How many times the list was read.</summary>
    public int WorkflowsCalls => Volatile.Read(ref _workflowsCalls);

    /// <summary>How many times one workflow was read.</summary>
    public int WorkflowCalls => Volatile.Read(ref _workflowCalls);

    /// <summary>How many times one workflow was read with ?revision=latest (#3303).</summary>
    public int WorkflowNewestCalls => Volatile.Read(ref _workflowNewestCalls);

    /// <summary>How many times a workflow's runs were read.</summary>
    public int WorkflowRunsCalls => Volatile.Read(ref _workflowRunsCalls);

    /// <summary>How many times one run was read.</summary>
    public int WorkflowRunCalls => Volatile.Read(ref _workflowRunCalls);

    /// <summary>GET /sindri/workflows?includeArchived=true's answer; null serves <see cref="WorkflowsAnswer"/> (no archived rows).</summary>
    public RouteAnswer? AllWorkflowsAnswer { get; set; }

    /// <summary>How many times the includeArchived list was read.</summary>
    public int AllWorkflowsCalls => Volatile.Read(ref _allWorkflowsCalls);

    /// <summary>The list Home's Running panel reads; its own answer, so it moves no count or gate of the Workflows page's read.</summary>
    public RouteAnswer RunningRunsAnswer { get; set; } = new(System.Net.HttpStatusCode.OK, """{"workflows":[]}""");

    public Task<Result<WorkflowList>> RunningRuns(Uri api, CancellationToken cancellationToken) =>
        Task.FromResult(Answer<WorkflowList>(api, WorkflowRoutes.List(), RunningRunsAnswer));

    public Task<Result<WorkflowList>> WorkflowsIncludingArchived(Uri api, CancellationToken cancellationToken)
    {
        _ = Interlocked.Increment(ref _allWorkflowsCalls);
        return Task.FromResult(Answer<WorkflowList>(api, WorkflowRoutes.ListAll(), AllWorkflowsAnswer ?? WorkflowsAnswer));
    }

    public async Task<Result<WorkflowList>> Workflows(Uri api, CancellationToken cancellationToken)
    {
        _ = Interlocked.Increment(ref _workflowsCalls);
        await WaitFor(WorkflowsGate, cancellationToken).ConfigureAwait(false);
        return Answer<WorkflowList>(api, WorkflowRoutes.List(), WorkflowsAnswer);
    }

    public async Task<Result<WorkflowView>> Workflow(Uri api, string slug, CancellationToken cancellationToken)
    {
        _ = Interlocked.Increment(ref _workflowCalls);
        await WaitFor(WorkflowGates.GetValueOrDefault(slug), cancellationToken).ConfigureAwait(false);
        var answer = WorkflowAnswers.TryGetValue(slug, out var own) ? own : RouteAnswer.Problem("workflows-slug", "not-found");
        return Answer<WorkflowView>(api, WorkflowRoutes.One(slug), answer);
    }

    /// <summary>What GET /workflows/{slug}?revision=latest answers per slug; the plain answer when none is set.</summary>
    public Dictionary<string, RouteAnswer> WorkflowNewestAnswers { get; } = new(StringComparer.Ordinal);

    public async Task<Result<WorkflowView>> WorkflowNewest(Uri api, string slug, CancellationToken cancellationToken)
    {
        _ = Interlocked.Increment(ref _workflowNewestCalls);
        await WaitFor(WorkflowGates.GetValueOrDefault(slug), cancellationToken).ConfigureAwait(false);
        var answer = WorkflowNewestAnswers.TryGetValue(slug, out var newest) ? newest : WorkflowAnswers.TryGetValue(slug, out var own) ? own : RouteAnswer.Problem("workflows-slug", "not-found");
        return Answer<WorkflowView>(api, WorkflowRoutes.Newest(slug), answer);
    }

    /// <summary>What GET /workflows/{slug}?revision=N answers per slug and revision; a not-found problem when none is set (#4786).</summary>
    public Dictionary<(string Slug, int Revision), RouteAnswer> WorkflowAtAnswers { get; } = [];

    /// <summary>How many times one named revision of a workflow was read (#4786).</summary>
    public int WorkflowAtCalls => Volatile.Read(ref _workflowAtCalls);

    public Task<Result<WorkflowView>> WorkflowAt(Uri api, string slug, int revision, CancellationToken cancellationToken)
    {
        _ = Interlocked.Increment(ref _workflowAtCalls);
        var answer = WorkflowAtAnswers.TryGetValue((slug, revision), out var own) ? own : RouteAnswer.Problem("workflows-slug", "not-found");
        return Task.FromResult(Answer<WorkflowView>(api, WorkflowRoutes.At(slug, revision), answer));
    }

    public async Task<Result<WorkflowRunList>> WorkflowRuns(Uri api, string slug, CancellationToken cancellationToken)
    {
        _ = Interlocked.Increment(ref _workflowRunsCalls);
        await WaitFor(WorkflowGates.GetValueOrDefault(slug), cancellationToken).ConfigureAwait(false);
        var answer = WorkflowRunsAnswers.TryGetValue(slug, out var own) ? own : RouteAnswer.Problem("workflows-slug-runs", "unknown-workflow");
        return Answer<WorkflowRunList>(api, WorkflowRoutes.Runs(slug), answer);
    }

    private static readonly string[] _going = ["queued", "running", "waiting"];

    /// <summary>The slug's runs answer with only the runs that aren't over, as the server filters it.</summary>
    public async Task<Result<WorkflowRunList>> WorkflowRunsGoing(Uri api, string slug, CancellationToken cancellationToken)
    {
        await WaitFor(WorkflowGates.GetValueOrDefault(slug), cancellationToken).ConfigureAwait(false);
        var answer = WorkflowRunsAnswers.TryGetValue(slug, out var own) ? own : RouteAnswer.Problem("workflows-slug-runs", "unknown-workflow");
        var all = Answer<WorkflowRunList>(api, WorkflowRoutes.RunsGoing(slug), answer);
        return all.IsError ? all : all.Value with { Runs = [.. all.Value.Runs.Where(static r => _going.Contains(r.Status))] };
    }

    public async Task<Result<WorkflowRunList>> WorkflowRunsPage(Uri api, string slug, string before, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _workflowRunsPages.Add((slug, before));
        }

        await WaitFor(WorkflowRunsPageGate, cancellationToken).ConfigureAwait(false);
        var answer = WorkflowRunsPageAnswer?.Invoke(slug, before) ?? RouteAnswer.Problem("workflows-slug-runs", "unknown-workflow");
        return Answer<WorkflowRunList>(api, WorkflowRoutes.Runs(slug, before), answer);
    }

    public async Task<Result<WorkflowRunView>> WorkflowRun(Uri api, string runId, CancellationToken cancellationToken)
    {
        _ = Interlocked.Increment(ref _workflowRunCalls);
        await WaitFor(WorkflowRunGates.GetValueOrDefault(runId), cancellationToken).ConfigureAwait(false);
        var answer = WorkflowRunAnswers.TryGetValue(runId, out var own) ? own : RouteAnswer.Problem("workflow-runs-run", "not-found");
        return Answer<WorkflowRunView>(api, WorkflowRoutes.Run(runId), answer);
    }

    public Task<Result<StepMessageView>> LastStepMessage(Uri api, string runId, CancellationToken cancellationToken) =>
        StepMessageOf(api, runId, WorkflowRoutes.LastMessage(runId), cancellationToken);

    public Task<Result<StepMessageView>> StepMessage(Uri api, string runId, string node, int item, CancellationToken cancellationToken) =>
        StepMessageOf(api, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{runId} {node} {item}"), WorkflowRoutes.LastMessage(runId, node, item), cancellationToken);

    private async Task<Result<StepMessageView>> StepMessageOf(Uri api, string key, string route, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _stepMessageCalls.Add(key);
        }

        await WaitFor(StepMessageGate, cancellationToken).ConfigureAwait(false);
        var answer = StepMessageAnswers.TryGetValue(key, out var own) ? own : RouteAnswer.Api("workflow-runs-run-last-message", "unrecorded");
        return Answer<StepMessageView>(api, route, answer);
    }

    public Task<Result<WorkflowRunStarted>> StartWorkflowRun(Uri api, string slug, CancellationToken cancellationToken) =>
        StartWorkflowRun(api, slug, payloadJson: null, cancellationToken);

    public async Task<Result<WorkflowRunStarted>> StartWorkflowRun(Uri api, string slug, string? payloadJson, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _startedWorkflows.Add(slug);
            _startedWorkflowPayloads.Add((slug, payloadJson));
        }

        await WaitFor(StartWorkflowRunGate, cancellationToken).ConfigureAwait(false);
        return Answer<WorkflowRunStarted>(api, WorkflowRoutes.Runs(slug), StartWorkflowRunAnswer);
    }

    /// <summary>POST /sindri/workflow-runs/{run}/rerun's answer: a started re-run "morning-check@1:4" of "morning-check@1:1" by default.</summary>
    public RouteAnswer RerunWorkflowRunAnswer { get; set; } = new(System.Net.HttpStatusCode.OK, """{"run":"morning-check@1:4","status":"started","source":"morning-check@1:1","restored":["start"],"rerun":["agent"]}""");

    /// <summary>Holds POST .../rerun until a test releases it (the call is recorded first).</summary>
    public TaskCompletionSource? RerunWorkflowRunGate { get; set; }

    /// <summary>Every re-run sent, in order: the source run and the step.</summary>
    public IReadOnlyList<(string Run, string FromNode)> RerunWorkflowRuns { get { lock (_gate) { return [.. _rerunWorkflowRuns]; } } }

    private readonly List<(string Run, string FromNode)> _rerunWorkflowRuns = [];

    /// <summary>The re-runs of <see cref="RerunWorkflowRuns"/> that asked to continue the step instead of starting it over.</summary>
    public IReadOnlyList<(string Run, string FromNode)> ContinuedWorkflowRuns { get { lock (_gate) { return [.. _continuedWorkflowRuns]; } } }

    private readonly List<(string Run, string FromNode)> _continuedWorkflowRuns = [];

    public async Task<Result<WorkflowRerunStarted>> RerunWorkflowRun(Uri api, string runId, string fromNode, bool carryOn, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _rerunWorkflowRuns.Add((runId, fromNode));
            if (carryOn)
            {
                _continuedWorkflowRuns.Add((runId, fromNode));
            }
        }

        await WaitFor(RerunWorkflowRunGate, cancellationToken).ConfigureAwait(false);
        return Answer<WorkflowRerunStarted>(api, WorkflowRoutes.Rerun(runId), RerunWorkflowRunAnswer);
    }

    public async Task<Result<WorkflowRunCancelled>> CancelWorkflowRun(Uri api, string runId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _cancelledWorkflowRuns.Add(runId);
        }

        await WaitFor(CancelWorkflowRunGate, cancellationToken).ConfigureAwait(false);
        return Answer<WorkflowRunCancelled>(api, WorkflowRoutes.Cancel(runId), CancelWorkflowRunAnswer);
    }

    public Task<Result<WorkflowRunSeen>> MarkWorkflowRunSeen(Uri api, string runId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _seenWorkflowRuns.Add(runId);
        }

        return Task.FromResult(Answer<WorkflowRunSeen>(api, WorkflowRoutes.Seen(runId), MarkWorkflowRunSeenAnswer));
    }

    internal List<IReadOnlyList<Aw.Sindri.Contracts.Notices.ShownNotice>> ClearedNotices { get; } = [];

    /// <summary>When set, POST /sindri/needs-you/notices/clear answers this refusal.</summary>
    internal RouteAnswer? ClearNoticesRefusal { get; set; }

    public Task<Result<Aw.Sindri.Contracts.Notices.NoticesCleared>> ClearNotices(Uri api, IReadOnlyList<Aw.Sindri.Contracts.Notices.ShownNotice> notices, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            ClearedNotices.Add(notices);
        }

        return Task.FromResult(ClearNoticesRefusal is { } refusal
            ? Answer<Aw.Sindri.Contracts.Notices.NoticesCleared>(api, "/sindri/needs-you/notices/clear", refusal)
            : new Aw.Sindri.Contracts.Notices.NoticesCleared(notices.Count));
    }

    internal List<(string Run, string Node, AnswerStepBody Body)> AnsweredSteps { get; } = [];

    /// <summary>Holds each answer until completed.</summary>
    public TaskCompletionSource? AnswerStepGate { get; set; }

    /// <summary>Refuses each answer while set.</summary>
    public Error? AnswerStepRefusal { get; set; }

    public async Task<Result<StepAnswered>> AnswerStep(Uri api, string runId, string node, AnswerStepBody answer, CancellationToken cancellationToken)
    {
        AnsweredSteps.Add((runId, node, answer));
        await WaitFor(AnswerStepGate, cancellationToken).ConfigureAwait(false);
        return AnswerStepRefusal is { } refused ? refused : new StepAnswered(answer.Choice ?? answer.Text ?? string.Empty);
    }

    public async Task<Result<AgentNodeControlled>> TakeOverAgentNode(Uri api, string runId, string node, int itemIndex, CancellationToken cancellationToken)
    {
        Record("takeover", runId, node, itemIndex);
        await WaitFor(AgentNodeControlGate, cancellationToken).ConfigureAwait(false);
        return Answer<AgentNodeControlled>(api, WorkflowRoutes.TakeOver(runId, node), TakeOverAgentNodeAnswer);
    }

    public async Task<Result<AgentNodeControlled>> HandBackAgentNode(Uri api, string runId, string node, int itemIndex, CancellationToken cancellationToken)
    {
        Record("handback", runId, node, itemIndex);
        await WaitFor(AgentNodeControlGate, cancellationToken).ConfigureAwait(false);
        return Answer<AgentNodeControlled>(api, WorkflowRoutes.HandBack(runId, node), HandBackAgentNodeAnswer);
    }

    private void Record(string verb, string runId, string node, int itemIndex)
    {
        lock (_gate)
        {
            _agentNodeControls.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{verb} {runId} {node} {itemIndex}"));
        }
    }

    /// <summary>One POST .../ops the fake got.</summary>
    /// <param name="Slug">The workflow.</param>
    /// <param name="BaseRevision">The base revision sent.</param>
    /// <param name="Ops">The ops, as the JSON array text sent.</param>
    internal sealed record AppliedOps(string Slug, int BaseRevision, string Ops);

    /// <summary>GET /sindri/workflows/templates's answer: a refusal until a test serves a list.</summary>
    public RouteAnswer WorkflowTemplatesAnswer { get; set; } = RouteAnswer.Problem(System.Net.HttpStatusCode.NotFound, "SND-GRAPH-008", "no templates served");

    /// <summary>Holds GET /sindri/workflows/templates until a test releases it (the call is recorded first).</summary>
    public TaskCompletionSource? WorkflowTemplatesGate { get; set; }

    /// <summary>GET /sindri/workflows/blocks's answer: a refusal until a test serves a block list.</summary>
    public RouteAnswer WorkflowBlocksAnswer { get; set; } = RouteAnswer.Problem(System.Net.HttpStatusCode.NotFound, "SND-GRAPH-008", "no blocks served");

    /// <summary>POST /sindri/workflows's answer: the created golden by default (a ProblemDetails, such as SND-GRAPH-009 for a taken slug, to test a refusal).</summary>
    public RouteAnswer CreateWorkflowAnswer { get; set; } = RouteAnswer.Api("workflows", "created");

    /// <summary>Holds POST /sindri/workflows until a test releases it (the call is recorded first).</summary>
    public TaskCompletionSource? CreateWorkflowGate { get; set; }

    /// <summary>The slug and template of every create sent, in order.</summary>
    public IReadOnlyList<(string Slug, string Template)> CreatedWorkflows { get { lock (_gate) { return [.. _createdWorkflows]; } } }

    /// <summary>POST .../ops's answer.</summary>
    public RouteAnswer ApplyWorkflowOpsAnswer { get; set; } = RouteAnswer.Api("workflows-slug-ops", "ops-applied");

    /// <summary>Holds POST .../ops until a test releases it (the call is recorded first).</summary>
    public TaskCompletionSource? ApplyWorkflowOpsGate { get; set; }

    /// <summary>POST .../activate's answer.</summary>
    public RouteAnswer ActivateWorkflowAnswer { get; set; } = RouteAnswer.Api("workflows-slug-activate", "activated");

    /// <summary>POST .../pause's answer.</summary>
    public RouteAnswer PauseWorkflowAnswer { get; set; } = RouteAnswer.Api("workflows-slug-pause", "paused");

    /// <summary>Holds POST .../activate and .../pause until a test releases it (the call is recorded first).</summary>
    public TaskCompletionSource? WorkflowStateGate { get; set; }

    /// <summary>The workflows Activate was sent for, in order.</summary>
    public IReadOnlyList<string> ActivatedWorkflows { get { lock (_gate) { return [.. _activatedWorkflows]; } } }

    /// <summary>The workflows Pause was sent for, in order.</summary>
    public IReadOnlyList<string> PausedWorkflows { get { lock (_gate) { return [.. _pausedWorkflows]; } } }

    /// <summary>DELETE /sindri/workflows/{slug}'s answer.</summary>
    public RouteAnswer DeleteWorkflowAnswer { get; set; } = RouteAnswer.Api("workflows-slug", "archived");

    /// <summary>Holds DELETE /sindri/workflows/{slug} until a test releases it (the call is recorded first).</summary>
    public TaskCompletionSource? DeleteWorkflowGate { get; set; }

    /// <summary>The workflows Delete was sent for, in order.</summary>
    public IReadOnlyList<string> DeletedWorkflows { get { lock (_gate) { return [.. _deletedWorkflows]; } } }

    /// <summary>POST /sindri/workflows/validate's answer: no findings unless a test serves some (#3803).</summary>
    public RouteAnswer ValidateWorkflowAnswer { get; set; } = RouteAnswer.UiScenarios("workflows-validate", "passed");

    /// <summary>The workflows validate was sent for, in order.</summary>
    public IReadOnlyList<string> ValidatedWorkflows { get { lock (_gate) { return [.. _validatedWorkflows]; } } }

    /// <summary>The revision each validate asked for (null: the newest), in the order of <see cref="ValidatedWorkflows"/>.</summary>
    public IReadOnlyList<int?> ValidatedRevisions { get { lock (_gate) { return [.. _validatedRevisions]; } } }

    /// <summary>The ops sent, in order.</summary>
    internal IReadOnlyList<AppliedOps> AppliedWorkflowOps { get { lock (_gate) { return [.. _appliedOps]; } } }

    public async Task<Result<WorkflowValidated>> ValidateWorkflow(Uri api, string slug, int? revision, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _validatedWorkflows.Add(slug);
            _validatedRevisions.Add(revision);
        }

        var answer = ValidateWorkflowAnswer;   // what was served when the call was made: a held call answers with it late
        await HoldValidate(cancellationToken).ConfigureAwait(false);
        return Answer<WorkflowValidated>(api, WorkflowRoutes.Validate(), answer);
    }

    public async Task<Result<WorkflowTemplateList>> WorkflowTemplates(Uri api, CancellationToken cancellationToken)
    {
        var answer = Answer<WorkflowTemplateList>(api, WorkflowRoutes.Templates(), WorkflowTemplatesAnswer);   // taken at the call: a held read answers what was served then
        await WaitFor(WorkflowTemplatesGate, cancellationToken).ConfigureAwait(false);
        return answer;
    }

    public Task<Result<WorkflowBlockList>> WorkflowBlocks(Uri api, CancellationToken cancellationToken) =>
        Task.FromResult(Answer<WorkflowBlockList>(api, WorkflowRoutes.Blocks(), WorkflowBlocksAnswer));

    public async Task<Result<WorkflowCreated>> CreateWorkflow(Uri api, string slug, string template, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _createdWorkflows.Add((slug, template));
        }

        await WaitFor(CreateWorkflowGate, cancellationToken).ConfigureAwait(false);
        return Answer<WorkflowCreated>(api, WorkflowRoutes.Create(), CreateWorkflowAnswer);
    }

    public async Task<Result<WorkflowOpsApplied>> ApplyWorkflowOps(Uri api, string slug, int baseRevision, string opsJson, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _appliedOps.Add(new AppliedOps(slug, baseRevision, opsJson));
        }

        await WaitFor(ApplyWorkflowOpsGate, cancellationToken).ConfigureAwait(false);
        return Answer<WorkflowOpsApplied>(api, WorkflowRoutes.Ops(slug), ApplyWorkflowOpsAnswer);
    }

    public async Task<Result<WorkflowActivated>> ActivateWorkflow(Uri api, string slug, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _activatedWorkflows.Add(slug);
        }

        await WaitFor(WorkflowStateGate, cancellationToken).ConfigureAwait(false);
        return Answer<WorkflowActivated>(api, WorkflowRoutes.Activate(slug), ActivateWorkflowAnswer);
    }

    public async Task<Result<WorkflowPaused>> PauseWorkflow(Uri api, string slug, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _pausedWorkflows.Add(slug);
        }

        await WaitFor(WorkflowStateGate, cancellationToken).ConfigureAwait(false);
        return Answer<WorkflowPaused>(api, WorkflowRoutes.Pause(slug), PauseWorkflowAnswer);
    }

    public async Task<Result<WorkflowArchived>> DeleteWorkflow(Uri api, string slug, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _deletedWorkflows.Add(slug);
        }

        await WaitFor(DeleteWorkflowGate, cancellationToken).ConfigureAwait(false);
        return Answer<WorkflowArchived>(api, WorkflowRoutes.One(slug), DeleteWorkflowAnswer);
    }
}
