using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Redaction;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Memory;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Toolkits;
using Aw.Sindri.Features;
using Aw.Sindri.Features.CreateMemory;
using Aw.Sindri.Features.ForgetMemoryFact;
using Aw.Sindri.Features.SearchMemory;
using Aw.Sindri.Features.WriteMemoryFact;
using Aw.Sindri.Infrastructure.Connections;
using Aw.Sindri.Infrastructure.Profile;
using Aw.Sindri.Infrastructure.Text;
using Aw.Sindri.Infrastructure.Workflows;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Connections;
using Aw.Sindri.Testing.Memory;
using Aw.Sindri.Testing.Workflow;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Temporalio.Worker;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>
/// Exercises the real templates/workflows/stock/main-health-watch-v1.yaml through the Temporal <see cref="GraphWorkflow"/> engine,
/// real <see cref="ConnectionToolAdapter"/> projection, real <see cref="StoredJson.Fit"/>, real <see cref="OnlyNewBlock"/>,
/// and real <see cref="WorkflowMemoryPort"/> with empty embeddings (keyword mode).
/// </summary>
[Lane(TestLane.Integration)]
public sealed class MainHealthWatchRunTests
{
    private const string ScheduleTrigger = """{"kind":"schedule","scheduledFor":"2026-12-30T23:45:00Z","localDate":"2026-12-30","weekday":"Wednesday"}""";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Red_transition_creates_one_card_writes_tagged_memory_notifies_once_and_repeat_red_stays_silent_with_empty_embeddings()
    {
        var env = await WatchEnv.Create();
        var bulkyRed = BulkyPayload([
            Run(52880261114, 464695966, "Main build", "fb3fa2a111111111111111111111111111111111", "in_progress", conclusion: null),
            Run(52866263781, 380319716, "CI", "311281e0e4000000000000000000000000000000", "completed", "failure"),
            Run(52866263709, 464695966, "Main build", "311281e0e4000000000000000000000000000000", "completed", "success"),
        ], padTo: 20);
        Assert.True(Encoding.UTF8.GetByteCount(bulkyRed) > NodeRunLimits.PayloadBytes * 3);
        env.Handler.NextBody = bulkyRed;

        await using var rig = await GraphRig.StartAsync(env.Blocks());
        var workflow = await rig.Define(env.Spec);

        var first = await RunTick(rig, workflow, occurrence: 1);
        var pollRow = (await rig.Runs.NodeRuns(first.Id, Token)).Value.Single(static n => n.NodeId.Value == "poll");

        Assert.False(pollRow.Truncated);
        Assert.DoesNotContain("status=completed", Assert.Single(env.Handler.RequestedUris), StringComparison.Ordinal);
        var card = Assert.Single(env.Boards.Cards);
        Assert.Equal("main-ci-red:jthorare/agentic-workflow:311281e", card.LocalKey);
        var fact = Assert.Single(env.Memory.AllFacts);
        Assert.Contains("main-ci-red-active", fact.Tags, StringComparer.Ordinal);
        Assert.True(fact.Embedding.IsEmpty);
        _ = Assert.Single(rig.Ports.Notified);
        Assert.Equal(1, rig.Seen.Count);

        var second = await RunTick(rig, workflow, occurrence: 2);

        Assert.False((await rig.NodeOutput(second.Id, "should_notify_red"))!["result"]!.GetValue<bool>());
        _ = Assert.Single(env.Boards.Cards);
        _ = Assert.Single(env.Memory.AllFacts);
        _ = Assert.Single(rig.Ports.Notified);
    }

    [Fact]
    public async Task Partial_green_with_in_progress_or_cancelled_sibling_holds_recovery_then_full_green_recovers_once_and_steady_green_stays_silent()
    {
        var env = await WatchEnv.Create();
        await using var rig = await GraphRig.StartAsync(env.Blocks());
        var workflow = await rig.Define(env.Spec);

        env.Handler.NextBody = TwoRunPayload("aaa1111000000000000000000000000000000000", "completed", "failure", "completed", "success");
        _ = await RunTick(rig, workflow, occurrence: 1);
        _ = Assert.Single(rig.Ports.Notified);
        _ = Assert.Single(env.Memory.AllFacts);

        env.Handler.NextBody = TwoRunPayload("bbb2222000000000000000000000000000000000", "in_progress", conclusion: null, "completed", "success");
        var inProgress = await RunTick(rig, workflow, occurrence: 2);
        Assert.Equal("pending", (await rig.NodeOutput(inProgress.Id, "parse"))!["result"]!["state"]!.GetValue<string>());
        _ = Assert.Single(rig.Ports.Notified);
        _ = Assert.Single(env.Memory.AllFacts);

        env.Handler.NextBody = TwoRunPayload("4e9a90fea3000000000000000000000000000000", "completed", "cancelled", "completed", "success");
        var cancelledSibling = await RunTick(rig, workflow, occurrence: 3);
        Assert.Equal("pending", (await rig.NodeOutput(cancelledSibling.Id, "parse"))!["result"]!["state"]!.GetValue<string>());
        _ = Assert.Single(rig.Ports.Notified);
        _ = Assert.Single(env.Memory.AllFacts);

        env.Handler.NextBody = TwoRunPayload("32cfcaa6a2000000000000000000000000000000", "completed", "success", "completed", "success");
        var recovered = await RunTick(rig, workflow, occurrence: 4);
        Assert.True((await rig.NodeOutput(recovered.Id, "was_red"))!["result"]!.GetValue<bool>());
        Assert.Equal(2, rig.Ports.Notified.Count);
        Assert.Equal("Main CI recovered on 32cfcaa", rig.Ports.Notified[1]);
        Assert.Empty(env.Memory.AllFacts);

        var steadyGreen = await RunTick(rig, workflow, occurrence: 5);
        Assert.False((await rig.NodeOutput(steadyGreen.Id, "was_red"))!["result"]!.GetValue<bool>());
        Assert.Equal(2, rig.Ports.Notified.Count);
    }

    [Fact]
    public async Task Mid_run_notify_failure_retries_red_and_recovery_alerts_on_next_tick_without_loss()
    {
        var env = await WatchEnv.Create();
        await using var rig = await NotifyFaultRig.StartAsync(env);

        env.Handler.NextBody = TwoRunPayload("aaa1111000000000000000000000000000000000", "completed", "failure", "completed", "success");
        rig.Notify.FailNext = true;
        Assert.Equal(WorkflowRunStatus.Failed, (await rig.Tick(occurrence: 1)).Status);
        Assert.Equal(0, rig.Seen.Count);
        Assert.Empty(rig.Notify.Posted);

        Assert.Equal(WorkflowRunStatus.Succeeded, (await rig.Tick(occurrence: 2)).Status);
        Assert.Equal(1, rig.Seen.Count);
        _ = Assert.Single(rig.Notify.Posted);
        _ = Assert.Single(env.Boards.Cards.Select(static c => c.LocalKey).Distinct(StringComparer.Ordinal));

        Assert.Equal(WorkflowRunStatus.Succeeded, (await rig.Tick(occurrence: 3)).Status);
        _ = Assert.Single(rig.Notify.Posted);

        env.Handler.NextBody = TwoRunPayload("bbb2222000000000000000000000000000000000", "completed", "success", "completed", "success");
        rig.Notify.FailNext = true;
        Assert.Equal(WorkflowRunStatus.Failed, (await rig.Tick(occurrence: 4)).Status);
        Assert.NotEmpty(env.Memory.AllFacts);
        _ = Assert.Single(rig.Notify.Posted);

        Assert.Equal(WorkflowRunStatus.Succeeded, (await rig.Tick(occurrence: 5)).Status);
        Assert.Equal(2, rig.Notify.Posted.Count);
        Assert.Equal("Main CI recovered on bbb2222", rig.Notify.Posted[1]);
        Assert.Empty(env.Memory.AllFacts);

        Assert.Equal(WorkflowRunStatus.Succeeded, (await rig.Tick(occurrence: 6)).Status);
        Assert.Equal(2, rig.Notify.Posted.Count);
    }

    private static string TwoRunPayload(string sha, string ciStatus, string? conclusion, string buildStatus, string buildConclusion) =>
        BulkyPayload([
            Run(202, 464695966, "Main build", sha, buildStatus, buildConclusion),
            Run(201, 380319716, "CI", sha, ciStatus, conclusion),
        ], padTo: 4);

    private static async Task<WorkflowRun> RunTick(GraphRig rig, (WorkflowId Id, WorkflowSlug Slug) workflow, int occurrence)
    {
        var run = await rig.Final((await rig.Trigger(workflow, occurrence, GraphConcurrency.OnePerWorkflow, ScheduleTrigger)).RunId);
        Assert.True(run.Status == WorkflowRunStatus.Succeeded, run.Error);
        return run;
    }

    private static JsonObject Run(long id, long workflowId, string name, string headSha, string status, string? conclusion) => new()
    {
        ["id"] = id,
        ["workflow_id"] = workflowId,
        ["name"] = name,
        ["display_title"] = "main commit",
        ["head_sha"] = headSha,
        ["head_branch"] = "main",
        ["event"] = "push",
        ["status"] = status,
        ["conclusion"] = conclusion,
        ["html_url"] = string.Create(CultureInfo.InvariantCulture, $"https://github.com/jthorare/agentic-workflow/actions/runs/{id}"),
        ["created_at"] = "2026-12-30T23:08:11Z",
        ["updated_at"] = "2026-12-30T23:12:45Z",
        ["run_number"] = 4821,
        ["run_attempt"] = 1,
        ["repository"] = new JsonObject
        {
            ["full_name"] = "jthorare/agentic-workflow",
            ["url"] = "https://api.github.com/repos/jthorare/agentic-workflow",
            ["owner"] = new JsonObject { ["login"] = "jthorare", ["bio"] = new string('r', 4000) },
        },
        ["head_repository"] = new JsonObject { ["full_name"] = "jthorare/agentic-workflow", ["urls"] = new string('h', 4000) },
        ["actor"] = new JsonObject { ["login"] = "jthorare", ["bio"] = new string('a', 4000) },
        ["head_commit"] = new JsonObject { ["id"] = headSha, ["message"] = new string('m', 4000) },
    };

    private static string BulkyPayload(IReadOnlyList<JsonObject> headRuns, int padTo)
    {
        var runs = new JsonArray([.. headRuns]);
        for (var i = headRuns.Count; i < padTo; i++)
        {
            runs.Add(Run(1000 - i, 380319716, "CI", string.Create(CultureInfo.InvariantCulture, $"old{i:D4}000000000000000000000000000000000"), "completed", "success"));
        }

        return new JsonObject { ["total_count"] = runs.Count, ["workflow_runs"] = runs }.ToJsonString();
    }

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "templates", "workflows", "stock")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Could not locate repository root holding templates/workflows/stock");
    }

    private sealed class WatchEnv
    {
        private WatchEnv(GraphSpec spec, ScriptedGitHubHandler handler, ConnectionToolAdapter connections, FakeBoardWritePort boards, InMemoryMemoryStore memory, WorkflowMemoryPort memoryPort)
        {
            Spec = spec;
            Handler = handler;
            Connections = connections;
            Boards = boards;
            Memory = memory;
            MemoryPort = memoryPort;
        }

        public GraphSpec Spec { get; }

        public ScriptedGitHubHandler Handler { get; }

        public ConnectionToolAdapter Connections { get; }

        public FakeBoardWritePort Boards { get; }

        public InMemoryMemoryStore Memory { get; }

        public WorkflowMemoryPort MemoryPort { get; }

        public IReadOnlyList<IGraphBlock> Blocks() =>
        [
            new ScheduleBlock(),
            new CallToolBlock(new EmptyToolkits(), Connections),
            new CodeBlock(new InProcessCodePort()),
            new BoardCardUpsertBlock(Boards),
            .. GraphBlockRegistry.MemoryBlocks(MemoryPort),
        ];

        public static async Task<WatchEnv> Create()
        {
            var boards = new FakeBoardWritePort();
            var board = (await boards.CreateBoard(new BoardToCreate("Work", Repo: "jthorare/agentic-workflow"), Token)).Value;
            var spec = LoadSpec(board.BoardId);

            var handler = new ScriptedGitHubHandler();
            var http = new HttpClient(handler, disposeHandler: false);
            var connStore = new InMemoryConnectionStore();
            var secrets = new FakeConnectionSecrets();
            var name = ConnectionName.Parse("github:default").Value;
            var pointer = secrets.Store(name, new TokenSet("ghp_test_token_0001", RefreshToken: null, ExpiresAt: null)).Value;
            _ = (await connStore.Upsert(ConnectionSamples.Oauth(name) with { Kind = ConnectionKind.OAuth, Preset = "github", SecretPointer = pointer }, Token)).Value;
            var connections = new ConnectionToolAdapter(connStore, secrets, new McpConnectionClient(http), http, new RedactingScrubber(Redactor.Default));

            var clock = new FakeTimeProvider(KnownInstants.Epoch);
            var ids = new SequentialIdGenerator();
            var callers = new AsyncLocalCallerContextAccessor(ids);
            var probe = new FakeProcessProbe();
            var ledger = new InMemorySindriStore(clock, probe);
            var held = new HeldLease();
            held.Hold((await ledger.Acquire(probe.Self(), Token)).Value);
            var memory = new InMemoryMemoryStore();
            var embedder = new UnavailableEmbedder();
            var scrubber = new NoScrub();
            _ = (await new CreateMemoryService(memory, scrubber, clock, callers).Handle(new CreateMemoryRequest("main-health-watch", Description: null), Token)).Value;
            var events = new MemoryEvents(held, ledger, new EventFactory(EventScope.ControlPlane, clock, ids, SliceHarness.Json, callers), clock);
            var memoryPort = new WorkflowMemoryPort(
                new SearchMemoryService(memory, embedder, clock),
                new WriteMemoryFactService(memory, embedder, scrubber, clock, ids, callers),
                new ForgetMemoryFactService(memory, clock, events, callers),
                callers,
                new InMemoryWorkflowRunStore(clock),
                clock);
            return new WatchEnv(spec, handler, connections, boards, memory, memoryPort);
        }

        private static GraphSpec LoadSpec(BoardId boardId)
        {
            var path = Path.Combine(FindRepoRoot(), "templates", "workflows", "stock", "main-health-watch-v1.yaml");
            var yaml = File.ReadAllText(path)
                .Replace("REPLACE_OWNER", "jthorare", StringComparison.Ordinal)
                .Replace("REPLACE_REPO", "agentic-workflow", StringComparison.Ordinal)
                .Replace("REPLACE_BOARD_ID", boardId.Value, StringComparison.Ordinal);
            var json = new YamlToJsonConverter().Convert(yaml);
            Assert.True(json.IsSuccess, json.IsError ? json.Error.ToString() : null);
            var parsed = GraphJson.Parse(json.Value);
            Assert.True(parsed.IsSuccess, parsed.IsError ? parsed.Error.ToString() : null);
            return parsed.Value;
        }
    }

    private sealed class NotifyFaultRig : IAsyncDisposable
    {
        private readonly SindriTimeSkippingServer _server;
        private readonly InMemoryWorkflowRunStore _runs;
        private readonly GraphRunStarter _starter;
        private readonly TemporalWorker _worker;
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _loop;
        private readonly (WorkflowId Id, WorkflowSlug Slug) _workflow;

        private NotifyFaultRig(SindriTimeSkippingServer server, InMemoryWorkflowRunStore runs, GraphRunStarter starter, TemporalWorker worker, FaultingNotifyPort notify, GraphTestBlocks.MemorySeen seen, (WorkflowId Id, WorkflowSlug Slug) workflow)
        {
            _server = server;
            _runs = runs;
            _starter = starter;
            _worker = worker;
            Notify = notify;
            Seen = seen;
            _workflow = workflow;
            _loop = _worker.ExecuteAsync(_stop.Token);
        }

        public FaultingNotifyPort Notify { get; }

        public GraphTestBlocks.MemorySeen Seen { get; }

        public static async Task<NotifyFaultRig> StartAsync(WatchEnv env)
        {
            var server = new SindriTimeSkippingServer();
            await server.InitializeAsync();
            var clock = new FakeTimeProvider(KnownInstants.Epoch);
            var runs = new InMemoryWorkflowRunStore(clock);
            var workflows = new InMemoryWorkflowStore(clock);
            var seen = new GraphTestBlocks.MemorySeen();
            var notify = new FaultingNotifyPort();
            var registry = new GraphBlockRegistry([new ConditionBlock(), new OnlyNewBlock(seen), new NotifyBlock(notify), .. env.Blocks()]);
            var probe = new FakeProcessProbe();
            var ledger = new InMemorySindriStore(clock, probe);
            var held = new HeldLease();
            held.Hold((await ledger.Acquire(probe.Self(), Token)).Value);
            var ids = new SequentialIdGenerator();
            var mirror = new GraphMirror(ledger, held, new EventFactory(EventScope.ControlPlane, clock, ids, SliceHarness.Json, new AsyncLocalCallerContextAccessor(ids)));
            const string queue = "main-health-watch-fault";
            var starter = new GraphRunStarter(runs, new TemporalGraphRunLauncher(_ => ValueTask.FromResult(Results.Success(server.Environment.Client)), queue), mirror, clock, NullLogger<GraphRunStarter>.Instance);
            var worker = new TemporalWorker(server.Environment.Client, new TemporalWorkerOptions(queue)
                .AddWorkflow<GraphWorkflow>()
                .AddWorkflow<GraphIterationWorkflow>()
                .AddAllActivities(new GraphRunActivities(runs, workflows, starter, mirror))
                .AddAllActivities(new GraphBlockActivities(registry, runs, workflows)));
            var id = WorkflowId.From("WF-00000000000000000000000000000009");
            var slug = WorkflowSlug.From("main-health-watch-fault");
            _ = (await workflows.Create(id, slug, env.Spec, "owner", Token)).Value;
            return new NotifyFaultRig(server, runs, starter, worker, notify, seen, (id, slug));
        }

        public async Task<WorkflowRun> Tick(int occurrence)
        {
            var started = (await _starter.Start(new GraphStartRequest(_workflow.Id, _workflow.Slug, Revision: 1, occurrence, ScheduleTrigger, GraphConcurrency.OnePerWorkflow), Token)).Value;
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
            limit.CancelAfter(TimeSpan.FromSeconds(30));
            while (true)
            {
                var run = (await _runs.Get(started.RunId, limit.Token)).Value;
                if (run.Status is WorkflowRunStatus.Succeeded or WorkflowRunStatus.Failed or WorkflowRunStatus.Cancelled)
                {
                    return run;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(50), limit.Token);
            }
        }

        public async ValueTask DisposeAsync()
        {
            await _stop.CancelAsync();
            try
            {
                await _loop;
            }
            catch (OperationCanceledException)
            {
                // expected on stop
            }

            _worker.Dispose();
            _stop.Dispose();
            await _server.DisposeAsync();
        }
    }

    private sealed class FaultingNotifyPort : INotifyPort
    {
        public bool FailNext { get; set; }

        public List<string> Posted { get; } = [];

        public ValueTask<Result<Unit>> Post(NotifySource source, string title, string? body, CancellationToken cancellationToken)
        {
            if (FailNext)
            {
                FailNext = false;
                return ValueTask.FromResult(Results.Failure<Unit>(SindriErrors.GraphBlockFailed.With("injected notify failure")));
            }

            Posted.Add(title);
            return ValueTask.FromResult<Result<Unit>>(Unit.Value);
        }
    }

    private sealed class ScriptedGitHubHandler : HttpMessageHandler
    {
        public string NextBody { get; set; } = """{"total_count":0,"workflow_runs":[]}""";

        public List<string> RequestedUris { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestedUris.Add(request.RequestUri!.ToString());
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(NextBody, Encoding.UTF8, "application/json"),
            });
        }
    }

    private sealed class UnavailableEmbedder : IMemoryEmbedder
    {
        public ValueTask<MemoryEmbedding> Embed(IReadOnlyList<string> texts, CancellationToken cancellationToken) =>
            ValueTask.FromResult(MemoryEmbedding.Unavailable("embedder offline"));
    }

    private sealed class EmptyToolkits : IRunningToolkits
    {
        public IReadOnlyList<Toolkit> Toolkits() => [];

        public ValueTask<Result<string>> CallTool(string toolkit, string tool, string argumentsJson, string caller, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Failure<string>(SindriErrors.ToolkitNotFound.With("no toolkits")));
    }

    private sealed class NoScrub : ITextScrubber
    {
        public string Scrub(string text) => text;
    }
}
