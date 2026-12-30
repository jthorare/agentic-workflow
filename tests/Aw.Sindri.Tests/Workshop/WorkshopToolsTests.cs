using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Infrastructure.Workshop.Tools;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.ContextCalls;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>Unit and integration tests for <see cref="WorkshopToolAuth"/> and the 6 'workshop_*' MCP tools.</summary>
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
    public async Task Workshop_reads_succeed_after_opt_in_and_enforce_cross_board_isolation()
    {
        var ct = TestContext.Current.CancellationToken;
        var store = new InMemoryWorkshopToolStore();
        _ = await store.SetAgentReadEnabled("acme/app", enabled: true, ct);
        store.Maps["brd-a"] = new WorkshopMapSnapshot("brd-a", "acme/app", 3, 2, ["GET /health", "POST /api/orders"], ["snap-1"]);
        store.Evidence.Add(new WorkshopEvidenceItem("ev-a", "brd-a", "acme/app", "http", "trace-1", "/api/orders", "POST /api/orders -> 200"));
        store.Evidence.Add(new WorkshopEvidenceItem("ev-b", "brd-b", "acme/other", "http", "trace-2", "/secret", "other board"));
        store.Capsules.Add(new WorkshopCapsuleItem("cap-a", "brd-a", "acme/app", "sha-aaa", "msn-1", "S1", "AC-1", "passed"));
        store.Capsules.Add(new WorkshopCapsuleItem("cap-b", "brd-b", "acme/other", "sha-bbb"));
        store.Comparisons["brd-a"] = new WorkshopCompareSnapshot("brd-a", "acme/app", "mv-1", 1, [new("base", "multiverse/mv-1/base", "1 order"), new("head", "multiverse/mv-1/head", "2 orders")]);
        var auth = new WorkshopToolAuth(store, new FakeTimeProvider(KnownInstants.Epoch));
        var caller = new WorkshopCallerScope("session", "brd-a", "acme/app");

        var map = await auth.ReadMap(caller, boardKey: null, "/api/orders", "snap-1", ct);
        var evidence = await auth.ReadEvidence(caller, new WorkshopEvidenceQuery(TraceKey: "trace-1"), ct);
        var capsule = await auth.ReadCapsule(caller, boardKey: null, "cap-a", missionFilter: null, ct);
        var compare = await auth.ReadCompare(caller, boardKey: null, "mv-1", ["head"], ct);

        Assert.Equal(["POST /api/orders"], map.Value.Routes, StringComparer.Ordinal);
        Assert.Equal("ev-a", Assert.Single(evidence.Value.Items).EvidenceKey);
        Assert.Equal("cap-a", Assert.Single(capsule.Value.Capsules).CapsuleKey);
        Assert.Equal("head", Assert.Single(compare.Value.Branches).World);
        Assert.Equal(SindriErrors.WorkshopScopeRefused.Code, (await auth.ReadMap(caller, "brd-b", routeFilter: null, snapshotFilter: null, ct)).Error.Code);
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

        Assert.True(run1.IsSuccess);
        Assert.False(run1.Value.AutoMergeAllowed);
        Assert.Equal(run1.Value, run2.Value);
        Assert.Equal(run1.Value, fetched.Value);
        Assert.Equal(SindriErrors.WorkshopScopeRefused.Code, (await auth.ReadResult(otherBoard, boardKey: null, "op-fixed-1", ct)).Error.Code);
        Assert.Equal(SindriErrors.WorkshopNotFound.Code, (await auth.ReadResult(confined, boardKey: null, "op-missing", ct)).Error.Code);
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task Mcp_host_exposes_six_workshop_tools_enforces_default_off_reads_and_reconciles_runs()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct);
        await using var mcp = await McpSession.Open(host, "alpha", ct);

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

        var mapOk = await mcp.Call("workshop_map", """{"route":"/webhooks"}""", ct);
        Assert.NotEqual(true, mapOk.IsError);
        Assert.Equal("POST /webhooks/order", mapOk.StructuredContent!.Value.GetProperty("routes")[0].GetString());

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

        public ValueTask<bool> IsAgentReadEnabled(string repoKey, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Enabled.TryGetValue(repoKey, out var v) && v);

        public ValueTask<Result<Unit>> SetAgentReadEnabled(string repoKey, bool enabled, CancellationToken cancellationToken)
        {
            Enabled[repoKey] = enabled;
            return ValueTask.FromResult(Results.Success(Unit.Value));
        }

        public ValueTask<WorkshopMapSnapshot> GetMap(string boardKey, string repoKey, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Maps.TryGetValue(boardKey, out var map) ? map : new WorkshopMapSnapshot(boardKey, repoKey, 0, 0, [], []));

        public ValueTask<IReadOnlyList<WorkshopEvidenceItem>> ListEvidence(string boardKey, CancellationToken cancellationToken) =>
            ValueTask.FromResult<IReadOnlyList<WorkshopEvidenceItem>>([.. Evidence.Where(e => string.Equals(e.BoardKey, boardKey, StringComparison.Ordinal))]);

        public ValueTask<WorkshopEvidenceItem?> FindEvidence(string evidenceKey, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Evidence.FirstOrDefault(e => string.Equals(e.EvidenceKey, evidenceKey, StringComparison.Ordinal)));

        public ValueTask<IReadOnlyList<WorkshopCapsuleItem>> ListCapsules(string boardKey, CancellationToken cancellationToken) =>
            ValueTask.FromResult<IReadOnlyList<WorkshopCapsuleItem>>([.. Capsules.Where(c => string.Equals(c.BoardKey, boardKey, StringComparison.Ordinal))]);

        public ValueTask<WorkshopCapsuleItem?> FindCapsule(string capsuleKey, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Capsules.FirstOrDefault(c => string.Equals(c.CapsuleKey, capsuleKey, StringComparison.Ordinal)));

        public ValueTask<WorkshopCompareSnapshot?> GetComparison(string boardKey, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Comparisons.TryGetValue(boardKey, out var c) ? c : null);

        public ValueTask<WorkshopRunOperation?> FindOperation(string operationKey, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Operations.FirstOrDefault(o => string.Equals(o.OperationKey, operationKey, StringComparison.Ordinal)));

        public ValueTask<Result<WorkshopRunOperation>> QueueOperation(WorkshopRunOperation operation, CancellationToken cancellationToken)
        {
            Operations.Add(operation);
            return ValueTask.FromResult(Results.Success(operation));
        }
    }
}
