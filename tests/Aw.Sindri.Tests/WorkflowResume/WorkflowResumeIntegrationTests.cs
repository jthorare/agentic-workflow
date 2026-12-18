using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Resume;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Host.Server;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.ApiGoldens;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.WorkflowResume;

/// <summary>
/// Real SQLite ledger + real HTTP GoldenHost integration tests for #5252:
/// dual-client concurrent HTTP race, mid-delivery crash + reconciler replay, and live git HEAD branch check.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class WorkflowResumeIntegrationTests
{
    private static readonly WorkflowId _workflow = WorkflowId.From("WF-00000000000000000000000000000052");
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("oncall-resume");
    private static readonly NodeId _ask = NodeId.From("ask");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Concurrent_http_clients_on_real_sqlite_ledger_produce_exactly_one_continuation()
    {
        var answerer = new FakeGraphRunAnswerer();
        await using var host = await GoldenHost.Start(temporary: true, Token, extra: services =>
            services.Replace(ServiceDescriptor.Singleton<IGraphRunAnswerer>(answerer)));
        var (run, qSeq) = await SeedOpenQuestion(host, occurrence: 1, Token);
        var route = $"/sindri/workflow-runs/{Uri.EscapeDataString(run.Id.Value)}/nodes/{_ask.Value}/resume";
        var body = $"{{\"choice\":\"ship\",\"questionSequence\":{qSeq.ToString(CultureInfo.InvariantCulture)},\"expectedAttempt\":1}}";
        var human = Human(host.Token.Value);

        var t1 = host.Http.Ask(Post(route, body, human));
        var t2 = host.Http.Ask(Post(route, body, human));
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

    [Fact]
    public async Task Git_worktree_branch_reader_detects_live_branch_change_and_detached_head()
    {
        var dir = Path.Combine(Path.GetTempPath(), "aw-wt-branch-" + RealTime.NewGuid().ToString("N"));
        try
        {
            var gitDir = Path.Combine(dir, ".git");
            _ = Directory.CreateDirectory(gitDir);
            await File.WriteAllTextAsync(Path.Combine(gitDir, "HEAD"), "ref: refs/heads/feat/moved\n", Token);

            var reader = new GitWorktreeBranchReader();
            var wt = new WorktreeRow(WorktreeId.From("wt_000000000052"), "acme/app", dir, "feat/original", Session: null, Card: null, PrimaryPr: null, Reclaimable: false, KnownInstants.Epoch);

            var moved = await reader.CurrentBranch(wt, Token);
            Assert.Equal("feat/moved", moved.Value);

            await File.WriteAllTextAsync(Path.Combine(gitDir, "HEAD"), "0123456789abcdef0123456789abcdef01234567\n", Token);
            var detached = await reader.CurrentBranch(wt, Token);
            Assert.Null(detached.Value);
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }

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
