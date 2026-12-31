using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.ContextCalls;
using Aw.Sindri.Tests.Ledger;
using Aw.Workshop.Core;
using Aw.Workshop.Infrastructure.Tools;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>Unit and integration tests for <see cref="WorkshopToolAuth"/>, <see cref="FileWorkshopToolStore"/>, and the 6 'workshop_*' MCP tools.</summary>
public sealed class WorkshopToolsTests
{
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
        Assert.Equal(WorkshopErrors.WorkshopScopeRefused.Code, collision.Error.Code);

        var statePath = Path.Combine(home.Path, "workshop", "tools-state.json");
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(statePath));
        }

        await File.WriteAllTextAsync(statePath, "{corrupt-json", ct);
        Assert.Equal(WorkshopErrors.WorkshopApprovalsUnusable.Code, (await store.IsAgentReadEnabled("acme/a", ct)).Error.Code);
        Assert.Equal(WorkshopErrors.WorkshopApprovalsUnusable.Code, (await store.SetAgentReadEnabled("acme/a", enabled: true, ct)).Error.Code);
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
            Assert.Equal(WorkshopErrors.WorkshopAgentReadDisabled.Code, denied.StructuredContent!.Value.GetProperty("code").GetString());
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
        Assert.Equal(WorkshopErrors.WorkshopScopeRefused.Code, crossBoard.StructuredContent!.Value.GetProperty("code").GetString());

        var queued = await mcp.Call("workshop_run", """{"capsule_id":"cap_demo","op_id":"op_demo_1"}""", ct);
        Assert.NotEqual(true, queued.IsError);
        Assert.False(queued.StructuredContent!.Value.GetProperty("autoMergeAllowed").GetBoolean());
        var fetched = await mcp.Call("workshop_result", """{"op_id":"op_demo_1"}""", ct);
        Assert.NotEqual(true, fetched.IsError);
        Assert.Equal("queued", fetched.StructuredContent!.Value.GetProperty("status").GetString());
    }
}
