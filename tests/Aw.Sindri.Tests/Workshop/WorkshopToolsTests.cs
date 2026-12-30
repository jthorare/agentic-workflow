using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Infrastructure.Workshop.Tools;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.ContextCalls;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>Unit and integration tests for <see cref="WorkshopToolAuth"/>, <see cref="FileWorkshopToolStore"/>, and the 6 'workshop_*' MCP tools.</summary>
public sealed class WorkshopToolsTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task Workshop_agent_read_defaults_to_false_and_refuses_all_four_read_tools()
    {
        var store = new InMemoryWorkshopToolStore();
        var auth = new WorkshopToolAuth(store, new FakeTimeProvider(KnownInstants.Epoch));
        var caller = new WorkshopCallerScope("session", "brd-a", "acme/app");
        var ct = TestContext.Current.CancellationToken;

        Assert.False(WorkshopToolAuth.DefaultAgentReadEnabled);
        Assert.Equal(SindriErrors.WorkshopAgentReadDisabled.Code, (await auth.ReadMap(caller, boardKey: null, routeFilter: null, snapshotFilter: null, ct)).Error.Code);
        Assert.Equal(SindriErrors.WorkshopAgentReadDisabled.Code, (await auth.ReadEvidence(caller, new WorkshopEvidenceQuery(), ct)).Error.Code);
        Assert.Equal(SindriErrors.WorkshopAgentReadDisabled.Code, (await auth.ReadCapsule(caller, boardKey: null, capsuleKey: null, missionFilter: null, ct)).Error.Code);
        Assert.Equal(SindriErrors.WorkshopAgentReadDisabled.Code, (await auth.ReadCompare(caller, boardKey: null, runKey: null, worlds: null, ct)).Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Workshop_reads_succeed_after_opt_in_and_enforce_cross_board_and_repo_ownership()
    {
        var ct = TestContext.Current.CancellationToken;
        var store = new InMemoryWorkshopToolStore();
        _ = await store.SetAgentReadEnabled("acme/app", enabled: true, ct);
        _ = await store.SetAgentReadEnabled("acme/other", enabled: true, ct);
        store.Maps["brd-a"] = new WorkshopMapSnapshot("brd-a", "acme/app", 3, 2, ["GET /health", "POST /api/orders"], ["snap-1"]);
        store.Maps["brd-b"] = new WorkshopMapSnapshot("brd-b", "acme/other", 1, 1, ["GET /private"], ["snap-b"]);
        store.Evidence.Add(new WorkshopEvidenceItem("ev-a", "brd-a", "acme/app", "http", "trace-1", "/api/orders", "POST /api/orders -> 200"));
        store.Evidence.Add(new WorkshopEvidenceItem("ev-b", "brd-b", "acme/other", "http", "trace-2", "/secret", "other board"));
        store.Capsules.Add(new WorkshopCapsuleItem("cap-a", "brd-a", "acme/app", "sha-aaa", "msn-1", "S1", "AC-1", "passed"));
        store.Capsules.Add(new WorkshopCapsuleItem("cap-b", "brd-b", "acme/other", "sha-bbb"));
        store.Comparisons["brd-a"] = new WorkshopCompareSnapshot("brd-a", "acme/app", "mv-1", 1, [new("base", "multiverse/mv-1/base", "1 order"), new("head", "multiverse/mv-1/head", "2 orders")]);
        var auth = new WorkshopToolAuth(store, new FakeTimeProvider(KnownInstants.Epoch));
        var caller = new WorkshopCallerScope("session", "brd-a", "acme/app");
        var repoOnlyCaller = new WorkshopCallerScope("session", BoardKey: null, "acme/app");

        var map = await auth.ReadMap(caller, boardKey: null, "/api/orders", "snap-1", ct);
        var evidence = await auth.ReadEvidence(caller, new WorkshopEvidenceQuery(TraceKey: "trace-1"), ct);
        var capsule = await auth.ReadCapsule(caller, boardKey: null, "cap-a", missionFilter: null, ct);
        var compare = await auth.ReadCompare(caller, boardKey: null, "mv-1", ["head"], ct);

        Assert.Equal(["POST /api/orders"], map.Value.Routes, StringComparer.Ordinal);
        Assert.Equal("ev-a", Assert.Single(evidence.Value.Items).EvidenceKey);
        Assert.Equal("cap-a", Assert.Single(capsule.Value.Capsules).CapsuleKey);
        Assert.Equal("head", Assert.Single(compare.Value.Branches).World);
        Assert.Equal(SindriErrors.WorkshopScopeRefused.Code, (await auth.ReadMap(caller, "brd-b", routeFilter: null, snapshotFilter: null, ct)).Error.Code);
        Assert.Equal(SindriErrors.WorkshopScopeRefused.Code, (await auth.ReadMap(repoOnlyCaller, "brd-b", routeFilter: null, snapshotFilter: null, ct)).Error.Code);
        Assert.Equal(SindriErrors.WorkshopScopeRefused.Code, (await auth.ReadEvidence(caller, new WorkshopEvidenceQuery(EvidenceKey: "ev-b"), ct)).Error.Code);
        Assert.Equal(SindriErrors.WorkshopScopeRefused.Code, (await auth.ReadCapsule(caller, boardKey: null, "cap-b", missionFilter: null, ct)).Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Workshop_compare_refuses_confined_agent_and_run_reconciles_idempotent_op_id()
    {
        var ct = TestContext.Current.CancellationToken;
        var store = new InMemoryWorkshopToolStore();
        _ = await store.SetAgentReadEnabled("acme/app", enabled: true, ct);
        store.Capsules.Add(new WorkshopCapsuleItem("cap-1", "brd-a", "acme/app", "sha-123"));
        var auth = new WorkshopToolAuth(store, new FakeTimeProvider(KnownInstants.Epoch));
        var confined = new WorkshopCallerScope("card-agent", "brd-a", "acme/app", IsConfined: true);
        var otherBoard = new WorkshopCallerScope("session", "brd-b", "acme/other");

        Assert.Equal(SindriErrors.WorkshopScopeRefused.Code, (await auth.ReadCompare(confined, boardKey: null, runKey: null, worlds: null, ct)).Error.Code);

        var run1 = await auth.TriggerRun(confined, new WorkshopRunInput(BoardKey: null, "cap-1", "base", "head", "msn-1", "S1", "AC-1", "op-fixed-1"), ct);
        var run2 = await auth.TriggerRun(confined, new WorkshopRunInput(BoardKey: null, "cap-1", "base", "head", "msn-1", "S1", "AC-1", "op-fixed-1"), ct);
        var fetched = await auth.ReadResult(confined, boardKey: null, "op-fixed-1", ct);
        var crossBoardRun = await auth.TriggerRun(otherBoard, new WorkshopRunInput(BoardKey: null, "cap-other", "base", "head", OperationKey: "op-fixed-1"), ct);

        Assert.True(run1.IsSuccess);
        Assert.False(run1.Value.AutoMergeAllowed);
        Assert.Equal(run1.Value, run2.Value);
        Assert.Equal(run1.Value, fetched.Value);
        Assert.Equal(SindriErrors.WorkshopScopeRefused.Code, crossBoardRun.Error.Code);
        Assert.Equal(SindriErrors.WorkshopScopeRefused.Code, (await auth.ReadResult(otherBoard, boardKey: null, "op-fixed-1", ct)).Error.Code);
        Assert.Equal(SindriErrors.WorkshopNotFound.Code, (await auth.ReadResult(confined, boardKey: null, "op-missing", ct)).Error.Code);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task File_tool_store_uses_0600_mode_fails_closed_on_corruption_and_guards_atomic_op_id()
    {
        using var home = new TempHome();
        var ct = TestContext.Current.CancellationToken;
        using var store = new FileWorkshopToolStore(home.Path);
        var opA = new WorkshopRunOperation(
            "op-race",
            "brd-a",
            "acme/a",
            "cap-a",
            "base",
            "head",
            "sha",
            MissionKey: null,
            StageTag: null,
            AcceptanceKey: null,
            "queued",
            AutoMergeAllowed: false,
            Verdict: null,
            KnownInstants.Epoch);
        var opB = opA with { BoardKey = "brd-b", RepoKey = "acme/b" };

        var first = await store.QueueOperation(opA, ct);
        var duplicate = await store.QueueOperation(opA, ct);
        var collision = await store.QueueOperation(opB, ct);

        Assert.True(first.IsSuccess);
        Assert.Equal(first.Value, duplicate.Value);
        Assert.Equal(SindriErrors.WorkshopScopeRefused.Code, collision.Error.Code);

        var statePath = Path.Combine(home.Path, "workshop", "tools-state.json");
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(statePath));
        }

        await File.WriteAllTextAsync(statePath, "{corrupt-json", ct);
        Assert.Equal(SindriErrors.WorkshopApprovalsUnusable.Code, (await store.IsAgentReadEnabled("acme/a", ct)).Error.Code);
        Assert.Equal(SindriErrors.WorkshopApprovalsUnusable.Code, (await store.SetAgentReadEnabled("acme/a", enabled: true, ct)).Error.Code);
        Assert.Equal("{corrupt-json", await File.ReadAllTextAsync(statePath, ct));
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task Mcp_host_exposes_six_workshop_tools_enforces_default_off_reads_and_blocks_spoofed_board_header()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct);
        await using var mcp = await McpSession.Open(host, "alpha", ct, ("X-Sindri-Board", "brd-other"));

        var tools = await mcp.Client.ListToolsAsync(cancellationToken: ct);
        string[] expected = ["workshop_map", "workshop_evidence", "workshop_capsule", "workshop_compare", "workshop_run", "workshop_result"];
        Assert.All(expected, name => Assert.Contains(tools, t => t.Name == name));

        foreach (var readTool in new[] { "workshop_map", "workshop_evidence", "workshop_capsule", "workshop_compare" })
        {
            var denied = await mcp.Call(readTool, "{}", ct);
            Assert.True(denied.IsError, readTool + " must default to refused");
            Assert.Equal(SindriErrors.WorkshopAgentReadDisabled.Code, denied.StructuredContent!.Value.GetProperty("code").GetString());
        }

        var store = (FileWorkshopToolStore)host.App.Services.GetRequiredService<IWorkshopToolStore>();
        Assert.True((await store.SetAgentReadEnabled("alpha", enabled: true, ct)).IsSuccess);
        Assert.True((await store.RecordMap(new WorkshopMapSnapshot("alpha", "alpha", 2, 1, ["POST /webhooks/order"], ["snap-head"]), ct)).IsSuccess);
        Assert.True((await store.RecordMap(new WorkshopMapSnapshot("brd-other", "beta", 1, 1, ["GET /other"], ["snap-b"]), ct)).IsSuccess);

        var mapOk = await mcp.Call("workshop_map", """{"route":"/webhooks"}""", ct);
        Assert.NotEqual(true, mapOk.IsError);
        Assert.Equal("POST /webhooks/order", mapOk.StructuredContent!.Value.GetProperty("routes")[0].GetString());

        var crossBoard = await mcp.Call("workshop_map", """{"board":"brd-other"}""", ct);
        Assert.True(crossBoard.IsError);
        Assert.Equal(SindriErrors.WorkshopScopeRefused.Code, crossBoard.StructuredContent!.Value.GetProperty("code").GetString());

        var queued = await mcp.Call("workshop_run", """{"capsule_id":"cap_demo","op_id":"op_demo_1"}""", ct);
        Assert.NotEqual(true, queued.IsError);
        Assert.False(queued.StructuredContent!.Value.GetProperty("autoMergeAllowed").GetBoolean());
        var fetched = await mcp.Call("workshop_result", """{"op_id":"op_demo_1"}""", ct);
        Assert.NotEqual(true, fetched.IsError);
        Assert.Equal("queued", fetched.StructuredContent!.Value.GetProperty("status").GetString());
    }

    private sealed class InMemoryWorkshopToolStore : IWorkshopToolStore
    {
        public Dictionary<string, bool> Enabled { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, WorkshopMapSnapshot> Maps { get; } = new(StringComparer.Ordinal);

        public List<WorkshopEvidenceItem> Evidence { get; } = [];

        public List<WorkshopCapsuleItem> Capsules { get; } = [];

        public Dictionary<string, WorkshopCompareSnapshot> Comparisons { get; } = new(StringComparer.Ordinal);

        public List<WorkshopRunOperation> Operations { get; } = [];

        public ValueTask<Result<bool>> IsAgentReadEnabled(string repoKey, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success(Enabled.TryGetValue(repoKey, out var v) && v));

        public ValueTask<Result<Unit>> SetAgentReadEnabled(string repoKey, bool enabled, CancellationToken cancellationToken)
        {
            Enabled[repoKey] = enabled;
            return ValueTask.FromResult(Results.Success(Unit.Value));
        }

        public ValueTask<Result<string?>> FindBoardRepo(string boardKey, CancellationToken cancellationToken)
        {
            var repo = Maps.TryGetValue(boardKey, out var map) ? map.RepoKey
                : Comparisons.TryGetValue(boardKey, out var cmp) ? cmp.RepoKey
                : Evidence.FirstOrDefault(e => string.Equals(e.BoardKey, boardKey, StringComparison.Ordinal))?.RepoKey
                ?? Capsules.FirstOrDefault(c => string.Equals(c.BoardKey, boardKey, StringComparison.Ordinal))?.RepoKey
                ?? Operations.FirstOrDefault(o => string.Equals(o.BoardKey, boardKey, StringComparison.Ordinal))?.RepoKey;
            return ValueTask.FromResult(Results.Success(repo));
        }

        public ValueTask<Result<WorkshopMapSnapshot>> GetMap(string boardKey, string repoKey, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success(Maps.TryGetValue(boardKey, out var map) ? map : new WorkshopMapSnapshot(boardKey, repoKey, 0, 0, [], [])));

        public ValueTask<Result<IReadOnlyList<WorkshopEvidenceItem>>> ListEvidence(string boardKey, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success<IReadOnlyList<WorkshopEvidenceItem>>([.. Evidence.Where(e => string.Equals(e.BoardKey, boardKey, StringComparison.Ordinal))]));

        public ValueTask<Result<WorkshopEvidenceItem?>> FindEvidence(string evidenceKey, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success(Evidence.FirstOrDefault(e => string.Equals(e.EvidenceKey, evidenceKey, StringComparison.Ordinal))));

        public ValueTask<Result<IReadOnlyList<WorkshopCapsuleItem>>> ListCapsules(string boardKey, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success<IReadOnlyList<WorkshopCapsuleItem>>([.. Capsules.Where(c => string.Equals(c.BoardKey, boardKey, StringComparison.Ordinal))]));

        public ValueTask<Result<WorkshopCapsuleItem?>> FindCapsule(string capsuleKey, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success(Capsules.FirstOrDefault(c => string.Equals(c.CapsuleKey, capsuleKey, StringComparison.Ordinal))));

        public ValueTask<Result<WorkshopCompareSnapshot?>> GetComparison(string boardKey, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success(Comparisons.TryGetValue(boardKey, out var c) ? c : null));

        public ValueTask<Result<WorkshopRunOperation?>> FindOperation(string operationKey, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success(Operations.FirstOrDefault(o => string.Equals(o.OperationKey, operationKey, StringComparison.Ordinal))));

        public ValueTask<Result<WorkshopRunOperation>> QueueOperation(WorkshopRunOperation operation, CancellationToken cancellationToken)
        {
            var existing = Operations.FirstOrDefault(o => string.Equals(o.OperationKey, operation.OperationKey, StringComparison.Ordinal));
            if (existing is not null)
            {
                return ValueTask.FromResult<Result<WorkshopRunOperation>>(
                    string.Equals(existing.BoardKey, operation.BoardKey, StringComparison.Ordinal)
                    && string.Equals(existing.RepoKey, operation.RepoKey, StringComparison.Ordinal)
                        ? existing
                        : SindriErrors.WorkshopScopeRefused.With($"operation '{operation.OperationKey}' belongs to another board or repo"));
            }

            Operations.Add(operation);
            return ValueTask.FromResult(Results.Success(operation));
        }
    }
}
