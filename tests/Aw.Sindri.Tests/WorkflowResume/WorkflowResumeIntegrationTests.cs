using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Resume;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Infrastructure.WorkflowResume;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.Mcp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.WorkflowResume;

/// <summary>
/// Real SQLite ledger + real HTTP GoldenHost integration tests for #5252:
/// barrier-synchronized dual-client HTTP race, mid-delivery crash + reconciler replay, kill-switch rollout, and live git HEAD branch check (regular &amp; linked worktrees).
/// </summary>
[Lane(TestLane.Integration)]
public sealed class WorkflowResumeIntegrationTests
{
    private static readonly WorkflowId _workflow = WorkflowId.From("WF-00000000000000000000000000000052");
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("oncall-resume");
    private static readonly NodeId _ask = NodeId.From("ask");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private sealed class DelayedAnswerer : IGraphRunAnswerer
    {
        private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public List<GraphAnswer> Answers { get; } = [];

        public Task Entered => _entered.Task;

        public void Release() => _release.TrySetResult();

        public async ValueTask<Result<Unit>> Answer(GraphAnswer answer, CancellationToken cancellationToken)
        {
            Answers.Add(answer);
            _ = _entered.TrySetResult();
            await _release.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            return Unit.Value;
        }

        public ValueTask<Result<GraphAnswer?>> Taken(GraphAnswer answer, CancellationToken cancellationToken) => ValueTask.FromResult<Result<GraphAnswer?>>((GraphAnswer?)null);
    }

    [Fact]
    public async Task Concurrent_http_clients_on_real_sqlite_ledger_produce_exactly_one_continuation()
    {
        var answerer = new DelayedAnswerer();
        await using var host = await GoldenHost.Start(temporary: true, Token, extra: services =>
            services.Replace(ServiceDescriptor.Singleton<IGraphRunAnswerer>(answerer)));
        await using var pump = McpPump.Start(host);
        var (run, qSeq) = await SeedOpenQuestion(host, occurrence: 1, Token);
        var route = $"/sindri/workflow-runs/{Uri.EscapeDataString(run.Id.Value)}/nodes/{_ask.Value}/resume";
        var body = $"{{\"choice\":\"ship\",\"questionSequence\":{qSeq.ToString(CultureInfo.InvariantCulture)},\"expectedAttempt\":1}}";
        var human = Human(host.Token.Value);

        // Start client 1 and hold inside Phase 2 delivery so client 2 genuinely contends on the gate + SQLite ledger
        var t1 = host.Http.Ask(Post(route, body, human));
        await answerer.Entered.WaitAsync(TimeSpan.FromSeconds(5), Token);
        var t2 = host.Http.Ask(Post(route, body, human));
        await Task.Delay(50, Token);
        answerer.Release();
        var responses = await Task.WhenAll(t1, t2);

        Assert.Equal(1, responses.Count(static r => r.Status == HttpStatusCode.OK));
        var conflict = Assert.Single(responses, static r => r.Status == HttpStatusCode.Conflict);
        Assert.Contains(SindriErrors.GraphResumeAlreadyClaimed.Code, conflict.Body, StringComparison.Ordinal);
        _ = Assert.Single(answerer.Answers);

        var ledger = host.App.Services.GetRequiredService<ILedgerStore>();
        var events = (await ledger.ReadAfter(0, 500, Token)).Value;
        _ = Assert.Single(events, e => string.Equals(e.Envelope.Type, EventTypes.WorkflowResumeRequested, StringComparison.Ordinal));
        _ = Assert.Single(events, e => string.Equals(e.Envelope.Type, EventTypes.WorkflowAnswered, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Crash_between_sqlite_intent_and_delivery_reconciles_once_and_replay_is_a_no_op()
    {
        var answerer = new FakeGraphRunAnswerer();
        await using var host = await GoldenHost.Start(temporary: true, Token, extra: services =>
            services.Replace(ServiceDescriptor.Singleton<IGraphRunAnswerer>(answerer)));
        var (run, qSeq) = await SeedOpenQuestion(host, occurrence: 2, Token);

        var ledger = host.App.Services.GetRequiredService<ILedgerStore>();
        var held = host.App.Services.GetRequiredService<HeldLease>();
        var events = host.App.Services.GetRequiredService<EventFactory>();
        var intent = new WorkflowResumeIntentPayload(run.Id, _ask, qSeq, Text: null, Choice: "ship", "human:cli",
            WorkflowResumeKeys.DeliveryKey(run.Id, _ask, item: null, qSeq))
        {
            ExpectedAttempt = 2,
        };
        _ = (await ledger.Append(events.Entry(EventTypes.WorkflowResumeRequested, intent,
            WorkflowResumeKeys.Intent(run.Id, _ask, item: null, qSeq)), held.Current!, Token)).Value;
        await ViewScenarios.CatchUp(host, Token);

        await using var scope1 = host.App.Services.CreateAsyncScope();
        var pass1 = await scope1.ServiceProvider.GetRequiredService<IWorkflowResumeReconciler>().Reconcile(Token);
        await using var scope2 = host.App.Services.CreateAsyncScope();
        var pass2 = await scope2.ServiceProvider.GetRequiredService<IWorkflowResumeReconciler>().Reconcile(Token);

        Assert.True(pass1.IsSuccess);
        Assert.Equal(new WorkflowResumeReconcileSummary(Resumed: 1, AlreadyDelivered: 0, Stopped: 0, Deferred: 0), pass1.Value);
        Assert.True(pass2.IsSuccess);
        Assert.Equal(new WorkflowResumeReconcileSummary(Resumed: 0, AlreadyDelivered: 0, Stopped: 0, Deferred: 0), pass2.Value);
        var delivered = Assert.Single(answerer.Answers);
        Assert.Equal(intent.DeliveryKey, delivered.DeliveryKey);
        var all = (await ledger.ReadAfter(0, 500, Token)).Value;
        _ = Assert.Single(all, e => string.Equals(e.Envelope.Type, EventTypes.WorkflowAnswered, StringComparison.Ordinal));
    }

    // why: these routes keep no note, and an unknown field is skipped by default, so each refuses one by name
    [Theory]
    [InlineData("/sindri/workflow-runs/morning-check%401%3A1/nodes/ask/resume", "{\"choice\":\"ship\",\"questionSequence\":1,\"note\":\"later\"}")]
    [InlineData("/sindri/home/rows/gh%3Apr%3Ao%2Fr%231/act", "{\"action\":\"choose\",\"choice\":\"ship\",\"note\":\"later\"}")]
    public async Task A_route_that_keeps_no_note_refuses_one(string route, string body)
    {
        await using var host = await GoldenHost.Start(temporary: true, Token);

        var refused = await host.Http.Ask(Post(route, body, Human(host.Token.Value)));

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Contains("takes no 'note'", refused.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Kill_switch_over_http_returns_503_and_keeps_existing_boards_working()
    {
        await using var host = await GoldenHost.Start(temporary: true, Token, extra: services =>
            services.Replace(ServiceDescriptor.Singleton<IWorkflowResumeSwitch>(
                new EnvWorkflowResumeSwitch(name => string.Equals(name, "AW_SINDRI_NO_WORKFLOW_RESUME", StringComparison.Ordinal) ? "1" : null))));
        var (run, qSeq) = await SeedOpenQuestion(host, occurrence: 3, Token);
        var route = $"/sindri/workflow-runs/{Uri.EscapeDataString(run.Id.Value)}/nodes/{_ask.Value}/resume";
        var body = $"{{\"choice\":\"ship\",\"questionSequence\":{qSeq.ToString(CultureInfo.InvariantCulture)}}}";
        var human = Human(host.Token.Value);

        var refused = await host.Http.Ask(Post(route, body, human));
        var boards = await host.Http.Ask(Get("/sindri/boards", human));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.Status);
        Assert.Contains(SindriErrors.GraphResumeDisabled.Code, refused.Body, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, boards.Status);
    }

    [Fact]
    public async Task Git_worktree_branch_reader_handles_regular_linked_detached_and_missing_worktrees()
    {
        var root = Path.Combine(Path.GetTempPath(), "aw-wt-branch-" + RealTime.NewGuid().ToString("N"));
        try
        {
            var reader = new GitWorktreeBranchReader();
            var regular = Path.Combine(root, "regular");
            var gitDir = Path.Combine(regular, ".git");
            _ = Directory.CreateDirectory(gitDir);
            await File.WriteAllTextAsync(Path.Combine(gitDir, "HEAD"), "ref: refs/heads/feat/moved\n", Token);
            var wtRegular = MakeWorktree(regular, "feat/original");
            Assert.Equal("feat/moved", (await reader.CurrentBranch(wtRegular, Token)).Value);

            await File.WriteAllTextAsync(Path.Combine(gitDir, "HEAD"), "0123456789abcdef0123456789abcdef01234567\n", Token);
            Assert.Null((await reader.CurrentBranch(wtRegular, Token)).Value);

            var realGit = Path.Combine(root, "common", "worktrees", "wt1");
            _ = Directory.CreateDirectory(realGit);
            await File.WriteAllTextAsync(Path.Combine(realGit, "HEAD"), "ref: refs/heads/feat/linked-abs\n", Token);
            var linkedAbs = Path.Combine(root, "linked-abs");
            _ = Directory.CreateDirectory(linkedAbs);
            await File.WriteAllTextAsync(Path.Combine(linkedAbs, ".git"), $"gitdir: {realGit}\n", Token);
            Assert.Equal("feat/linked-abs", (await reader.CurrentBranch(MakeWorktree(linkedAbs, "feat/original"), Token)).Value);

            var linkedRel = Path.Combine(root, "linked-rel");
            _ = Directory.CreateDirectory(linkedRel);
            await File.WriteAllTextAsync(Path.Combine(linkedRel, ".git"), "gitdir: ../common/worktrees/wt1\n", Token);
            Assert.Equal("feat/linked-abs", (await reader.CurrentBranch(MakeWorktree(linkedRel, "feat/original"), Token)).Value);
            Assert.Null((await reader.CurrentBranch(MakeWorktree(Path.Combine(root, "does-not-exist"), "feat/original"), Token)).Value);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    private static WorktreeRow MakeWorktree(string path, string cachedBranch) =>
        new(WorktreeId.From("wt_000000000052"), "acme/app", path, cachedBranch, Session: null, Card: null, PrimaryPr: null, Reclaimable: false, KnownInstants.Epoch);

    private static async Task<(WorkflowRun Run, long QuestionSeq)> SeedOpenQuestion(GoldenHost host, int occurrence, CancellationToken ct)
    {
        var spec = new GraphSpec(Version: 1, Name: "On-call resume", Description: null, Concurrency: null, Resources: null,
            Nodes:
            [
                new GraphNode(NodeId.From("start"), "manual", Title: null, []),
                new GraphNode(_ask, "ask_owner", Title: "Approve?", new JsonObject { ["question"] = "Ship?" }),
            ],
            Edges: [new GraphEdge(NodeId.From("start"), "out", _ask)]);
        var workflows = host.App.Services.GetRequiredService<IWorkflowStore>();
        if ((await workflows.Get(_workflow, ct)).IsError)
        {
            _ = (await workflows.Create(_workflow, _slug, spec, "owner", ct)).Value;
            _ = (await workflows.Activate(_workflow, 1, ct)).Value;
        }

        var runs = host.App.Services.GetRequiredService<IWorkflowRunStore>();
        var run = new WorkflowRun(WorkflowRunId.Of(_slug, 1, occurrence), _workflow, 1, "{\"kind\":\"manual\"}",
            WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, host.Now(), EndedAt: null);
        _ = (await runs.Insert(run, ct)).Value;
        _ = (await runs.RecordNodeRun(new NodeRun(run.Id, _ask, 0, NodeRunStatus.Running, Input: null, Output: null, Truncated: false, Error: null, Usage: null), ct)).Value;

        var ledger = host.App.Services.GetRequiredService<ILedgerStore>();
        var held = host.App.Services.GetRequiredService<HeldLease>();
        var events = host.App.Services.GetRequiredService<EventFactory>();
        var q = new WorkflowQuestionPayload(run.Id, _ask, "Ship?", ["ship", "hold"], Default: null, TimeoutAt: null, "service:workflow");
        var appended = (await ledger.Append(events.Entry(EventTypes.WorkflowQuestion, q, WorkflowResumeKeys.Question(run.Id, _ask, item: null)), held.Current!, ct)).Value;
        await ViewScenarios.CatchUp(host, ct);
        return (run, appended.Sequence);
    }
}
