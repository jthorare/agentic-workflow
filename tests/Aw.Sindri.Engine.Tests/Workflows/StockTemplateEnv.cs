using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Memory;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Features;
using Aw.Sindri.Features.CreateMemory;
using Aw.Sindri.Features.ForgetMemoryFact;
using Aw.Sindri.Features.SearchMemory;
using Aw.Sindri.Features.WriteMemoryFact;
using Aw.Sindri.Infrastructure.Profile;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Memory;
using Aw.Sindri.Testing.Workflow;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>Runs one file of `templates/workflows/stock/` on <see cref="GraphRig"/> with the real blocks it uses: scripted collector output, a fake board and agent, and an in-memory memory.</summary>
internal sealed class StockTemplateEnv
{
    private const string ScheduleTrigger =
        """{"kind":"schedule","scheduledFor":"2026-12-30T10:00:00Z","localDate":"2026-12-30","weekday":"Wednesday"}""";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private StockTemplateEnv(
        BoardId boardId,
        ScriptedCommandGate commands,
        FakeBoardWritePort boards,
        FakeAgentNodeRuntime agents,
        InMemoryMemoryStore memory,
        ToggleEmbedder embedder,
        WorkflowMemoryPort memoryPort)
    {
        BoardId = boardId;
        Commands = commands;
        Boards = boards;
        Agents = agents;
        Memory = memory;
        Embedder = embedder;
        MemoryPort = memoryPort;
    }

    private string Template { get; init; } = string.Empty;

    public BoardId BoardId { get; }

    /// <summary>Gets more board placeholders of the template, each with the board that replaces it.</summary>
    public Dictionary<string, BoardId> BoardPlaceholders { get; } = new(StringComparer.Ordinal);

    public ScriptedCommandGate Commands { get; }

    public FakeBoardWritePort Boards { get; }

    public FakeAgentNodeRuntime Agents { get; }

    public InMemoryMemoryStore Memory { get; }

    public ToggleEmbedder Embedder { get; }

    public WorkflowMemoryPort MemoryPort { get; }

    public IReadOnlyList<IGraphBlock> Blocks() =>
    [
        new ScheduleBlock(),
        new CommandGateBlock(Commands, new NoPairedDevices()),
        new CodeBlock(new InProcessCodePort()),
        new InvariantGateBlock(),
        new BoardCardUpsertBlock(Boards),
        new BoardCardLinkBlock(Boards),
        .. GraphBlockRegistry.MemoryBlocks(MemoryPort),
    ];

    public GraphSpec LoadSpec(string repoSlug)
    {
        var path = Path.Combine(FindRepoRoot(), "templates", "workflows", "stock", Template);
        var yaml = File.ReadAllText(path)
            .Replace("REPO_PATH", "/tmp", StringComparison.Ordinal)
            .Replace("TOOLKIT_DIR", "/toolkit", StringComparison.Ordinal)
            .Replace("REPO_SLUG", repoSlug, StringComparison.Ordinal)
            .Replace("brd_00000000000000000000000000000000", BoardId.Value, StringComparison.Ordinal);
        foreach (var (placeholder, board) in BoardPlaceholders)
        {
            yaml = yaml.Replace(placeholder, board.Value, StringComparison.Ordinal);
        }

        var json = new YamlToJsonConverter().Convert(yaml);
        Assert.True(json.IsSuccess, json.IsError ? json.Error.ToString() : null);
        var parsed = GraphJson.Parse(json.Value);
        Assert.True(parsed.IsSuccess, parsed.IsError ? parsed.Error.ToString() : null);
        return parsed.Value;
    }

    public static async Task<StockTemplateEnv> Create(string template, string memoryName, bool embedderOnline)
    {
        var boards = new FakeBoardWritePort();
        var board = (await boards.CreateBoard(new BoardToCreate("Research", Repo: "acme/api"), Token)).Value;
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var ids = new SequentialIdGenerator();
        var callers = new AsyncLocalCallerContextAccessor(ids);
        var probe = new FakeProcessProbe();
        var ledger = new InMemorySindriStore(clock, probe);
        var held = new HeldLease();
        held.Hold((await ledger.Acquire(probe.Self(), Token)).Value);
        var memory = new InMemoryMemoryStore();
        var embedder = new ToggleEmbedder { Online = embedderOnline };
        var scrubber = new PassThroughScrubber();
        _ = (await new CreateMemoryService(memory, scrubber, clock, callers).Handle(new CreateMemoryRequest(memoryName, Description: null), Token)).Value;
        var events = new MemoryEvents(held, ledger, new EventFactory(EventScope.ControlPlane, clock, ids, SliceHarness.Json, callers), clock);
        var views = new InMemoryViewStore(SliceHarness.Json);
        var writeFact = new WriteMemoryFactService(memory, embedder, scrubber, clock, ids, callers, views);
        var memoryPort = new WorkflowMemoryPort(
            new SearchMemoryService(memory, embedder, clock),
            writeFact,
            new ForgetMemoryFactService(memory, clock, events, callers, views),
            callers,
            new InMemoryWorkflowRunStore(clock),
            clock);
        return new StockTemplateEnv(board.BoardId, new ScriptedCommandGate(), boards, new FakeAgentNodeRuntime(), memory, embedder, memoryPort) { Template = template };
    }

    /// <summary>Starts one scheduled run and waits until it ends.</summary>
    public static async Task<WorkflowRun> Tick(GraphRig rig, (WorkflowId Id, WorkflowSlug Slug) workflow, int occurrence)
    {
        var started = await rig.Trigger(workflow, occurrence, GraphConcurrency.OnePerWorkflow, ScheduleTrigger);
        return await rig.Final(started.RunId, TimeSpan.FromMinutes(2));
    }

    /// <summary>Starts one scheduled run, ends its skill session with <paramref name="ended"/> and waits until the run ends.</summary>
    public async Task<WorkflowRun> Audit(GraphRig rig, (WorkflowId Id, WorkflowSlug Slug) workflow, int occurrence, SkillNodeEnded ended)
    {
        var started = await rig.Trigger(workflow, occurrence, GraphConcurrency.OnePerWorkflow, ScheduleTrigger);
        await Agents.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);
        Agents.EndSkill(ended);
        return await rig.Final(started.RunId, TimeSpan.FromMinutes(2));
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

    internal sealed class ScriptedCommandGate : ICommandGatePort
    {
        public CommandGateRun Next { get; set; } = new(0, "{}", string.Empty);

        public ValueTask<Result<CommandGateRun>> Run(CommandGateAsk ask, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<CommandGateRun>>(Next);
    }

    private sealed class NoPairedDevices : IOwnerDevices
    {
        public ValueTask<Result<string?>> LiveName(DeviceId device, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<string?>>((string?)null);
    }

    internal sealed class ToggleEmbedder : IMemoryEmbedder
    {
        private static readonly float[] _unitVector = [1f, 0f, 0f, 0f];

        public bool Online { get; set; }

        public ValueTask<MemoryEmbedding> Embed(IReadOnlyList<string> texts, CancellationToken cancellationToken)
        {
            if (!Online)
            {
                return ValueTask.FromResult(MemoryEmbedding.Unavailable("embedder offline"));
            }

            ReadOnlyMemory<float>[] vectors = [.. texts.Select(static _ => (ReadOnlyMemory<float>)_unitVector)];
            return ValueTask.FromResult(MemoryEmbedding.Of(vectors, model: "test-embed:1"));
        }
    }
}
