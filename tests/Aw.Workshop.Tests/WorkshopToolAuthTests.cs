using Aw.Workshop.Core;
using Aw.Workshop.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Workshop.Tests;

public sealed class WorkshopToolAuthTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task Workshop_agent_read_defaults_to_false_and_refuses_all_four_read_tools()
    {
        var store = new InMemoryWorkshopToolStore();
        var auth = new WorkshopToolAuth(store, new FakeTimeProvider(DateTimeOffset.UnixEpoch));
        var caller = new WorkshopCallerScope("session", "brd-a", "acme/app");
        var ct = TestContext.Current.CancellationToken;

        Assert.False(WorkshopToolAuth.DefaultAgentReadEnabled);
        Assert.Equal(WorkshopErrors.WorkshopAgentReadDisabled.Code, (await auth.ReadMap(caller, boardKey: null, routeFilter: null, snapshotFilter: null, ct)).Error.Code);
        Assert.Equal(WorkshopErrors.WorkshopAgentReadDisabled.Code, (await auth.ReadEvidence(caller, new WorkshopEvidenceQuery(), ct)).Error.Code);
        Assert.Equal(WorkshopErrors.WorkshopAgentReadDisabled.Code, (await auth.ReadCapsule(caller, boardKey: null, capsuleKey: null, missionFilter: null, ct)).Error.Code);
        Assert.Equal(WorkshopErrors.WorkshopAgentReadDisabled.Code, (await auth.ReadCompare(caller, boardKey: null, runKey: null, worlds: null, ct)).Error.Code);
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
        var auth = new WorkshopToolAuth(store, new FakeTimeProvider(DateTimeOffset.UnixEpoch));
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
        Assert.Equal(WorkshopErrors.WorkshopScopeRefused.Code, (await auth.ReadMap(caller, "brd-b", routeFilter: null, snapshotFilter: null, ct)).Error.Code);
        Assert.Equal(WorkshopErrors.WorkshopScopeRefused.Code, (await auth.ReadMap(repoOnlyCaller, "brd-b", routeFilter: null, snapshotFilter: null, ct)).Error.Code);
        Assert.Equal(WorkshopErrors.WorkshopScopeRefused.Code, (await auth.ReadEvidence(caller, new WorkshopEvidenceQuery(EvidenceKey: "ev-b"), ct)).Error.Code);
        Assert.Equal(WorkshopErrors.WorkshopScopeRefused.Code, (await auth.ReadCapsule(caller, boardKey: null, "cap-b", missionFilter: null, ct)).Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Workshop_compare_refuses_confined_agent_and_run_reconciles_idempotent_op_id()
    {
        var ct = TestContext.Current.CancellationToken;
        var store = new InMemoryWorkshopToolStore();
        _ = await store.SetAgentReadEnabled("acme/app", enabled: true, ct);
        store.Capsules.Add(new WorkshopCapsuleItem("cap-1", "brd-a", "acme/app", "sha-123"));
        var auth = new WorkshopToolAuth(store, new FakeTimeProvider(DateTimeOffset.UnixEpoch));
        var confined = new WorkshopCallerScope("card-agent", "brd-a", "acme/app", IsConfined: true);
        var otherBoard = new WorkshopCallerScope("session", "brd-b", "acme/other");

        Assert.Equal(WorkshopErrors.WorkshopScopeRefused.Code, (await auth.ReadCompare(confined, boardKey: null, runKey: null, worlds: null, ct)).Error.Code);

        var run1 = await auth.TriggerRun(confined, new WorkshopRunInput(BoardKey: null, "cap-1", "base", "head", "msn-1", "S1", "AC-1", "op-fixed-1"), ct);
        var run2 = await auth.TriggerRun(confined, new WorkshopRunInput(BoardKey: null, "cap-1", "base", "head", "msn-1", "S1", "AC-1", "op-fixed-1"), ct);
        var fetched = await auth.ReadResult(confined, boardKey: null, "op-fixed-1", ct);
        var crossBoardRun = await auth.TriggerRun(otherBoard, new WorkshopRunInput(BoardKey: null, "cap-other", "base", "head", OperationKey: "op-fixed-1"), ct);

        Assert.True(run1.IsSuccess);
        Assert.False(run1.Value.AutoMergeAllowed);
        Assert.Equal(run1.Value, run2.Value);
        Assert.Equal(run1.Value, fetched.Value);
        Assert.Equal(WorkshopErrors.WorkshopScopeRefused.Code, crossBoardRun.Error.Code);
        Assert.Equal(WorkshopErrors.WorkshopScopeRefused.Code, (await auth.ReadResult(otherBoard, boardKey: null, "op-fixed-1", ct)).Error.Code);
        Assert.Equal(WorkshopErrors.WorkshopNotFound.Code, (await auth.ReadResult(confined, boardKey: null, "op-missing", ct)).Error.Code);
    }
}
