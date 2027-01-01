using System.Net;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.ContextCalls;
using Aw.Sindri.Tests.Graph;
using Aw.Sindri.Tests.Jobs;
using Aw.Sindri.Tests.Mcp;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A rule that pins a workflow is the owner's: an agent session can't make, change, pause or switch one off, and can't link a proof or review mark to a card.</summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
[Lane(TestLane.Integration)]
public sealed class BoardPinnedRuleSecurityTests
{
    private static readonly string[] _writes = [EventTypes.BoardBindingSaved, EventTypes.BoardColumnRuleSaved, EventTypes.BoardBindingStateSet];

    private const string Sha = "0123456789abcdef0123456789abcdef01234567";

    [Fact(Timeout = 60_000)]
    public async Task A_session_cannot_make_change_pause_or_switch_off_a_rule_that_pins_a_workflow()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var world = await McpWorld.Start(ct);
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);
        var board = await GateBoard(world.Host, mcp, ct);
        var route = $"/sindri/boards/{board}/bindings";
        var combined = await Saved(world.Host, route, """{"column":"In Review","event":"enter","workflow":"proof-gate","workflowOrder":"beforeSkills","skills":[{"skill":"review","input":"none"}],"guidance":"The owner's words."}""", ct);
        var alone = await Saved(world.Host, route, """{"column":"Drafts","event":"enter","workflow":"proof-gate"}""", ct);
        var ledger = world.Host.App.Services.GetRequiredService<ILedgerStore>();
        var before = (await ledger.Head(ct)).Value;

        string[] saves =
        [
            """{"column":"To Do","event":"enter","workflow":"proof-gate"}""",
            """{"column":"In Review","event":"enter","workflow":""}""",
            """{"column":"In Review","event":"enter","skills":[{"skill":"other","input":"none"}]}""",
            """{"column":"in review ","event":"enter","workflows":[]}""",
        ];
        foreach (var body in saves)
        {
            await RefusedBothWays(world.Host, mcp, (route, body), ("board_binding_save", $$"""{"board":"{{board}}",{{body[1..]}}"""), ct);
        }

        (string Rule, string State)[] changes =
        [
            (combined, """{"paused":true}"""), (combined, """{"disabled":true}"""),
            (alone, """{"paused":true}"""), (alone, """{"disabled":true}"""),
        ];
        foreach (var (id, state) in changes)
        {
            await RefusedBothWays(world.Host, mcp, ($"{route}/{id}/state", state), ("board_binding_set_state", $$"""{"board":"{{board}}","binding":"{{id}}",{{state[1..]}}"""), ct);
        }

        Assert.DoesNotContain((await ledger.ReadAfter(before, 500, ct)).Value, static e => _writes.Contains(e.Envelope.Type, StringComparer.Ordinal));
    }

    [Fact(Timeout = 60_000)]
    public async Task A_column_rule_with_no_workflow_stays_open_to_a_session()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var world = await McpWorld.Start(ct);
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);
        var board = await GateBoard(world.Host, mcp, ct);

        var saved = await mcp.Call("board_binding_save", $$"""{"board":"{{board}}","column":"To Do","event":"enter","skills":[{"skill":"review"}]}""", ct);
        Assert.True(saved.IsError != true, Text(saved));
        await ViewScenarios.CatchUp(world.Host, ct);
        var id = saved.StructuredContent!.Value.GetProperty("binding").GetProperty("id").GetString();
        var paused = await mcp.Call("board_binding_set_state", $$"""{"board":"{{board}}","binding":"{{id}}","paused":true}""", ct);

        Assert.True(paused.IsError != true, Text(paused));
    }

    [Fact(Timeout = 60_000)]
    public async Task Nobody_but_a_workflow_links_a_proof_or_review_mark_to_a_card()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var world = await McpWorld.Start(ct);
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);
        var board = (await mcp.Call("board_create", """{"name":"Link Board"}""", ct)).StructuredContent!.Value.GetProperty("board").GetProperty("id").GetString()!;
        var added = await mcp.Call("board_card_upsert", $$"""{"board":"{{board}}","title":"Forged","localKey":"forged"}""", ct);
        Assert.True(added.IsError != true, Text(added));
        var card = added.StructuredContent!.Value.GetProperty("card").GetProperty("id").GetString()!;
        await ViewScenarios.CatchUp(world.Host, ct);

        foreach (var mark in new[] { $"proof-passed:{Sha}@run", $"reviewed-sha:{Sha}@run", $" Proof-Passed:{Sha}@run" })
        {
            Refused(await mcp.Call("board_card_link", $$"""{"card":"{{card}}","evidence":"{{mark}}"}""", ct));
            var body = $$"""{"card":"{{card}}","kind":"evidence","reference":"{{mark}}"}""";
            Assert.Equal(SindriErrors.AuthRefused.Code, (await world.Host.Http.Ask(Post("/sindri/board-cards/link", body, ItemScenarios.Session("agent")))).Code);
            Assert.Equal(SindriErrors.AuthRefused.Code, (await world.Host.Http.Ask(Post("/sindri/board-cards/link", body, JobHost.Human(world.Host)))).Code);
        }

        var plain = await mcp.Call("board_card_link", $$"""{"card":"{{card}}","evidence":"https://example.test/proof-passed:1"}""", ct);
        Assert.True(plain.IsError != true, Text(plain));
    }

    private static async Task<string> GateBoard(GoldenHost host, McpSession mcp, CancellationToken ct)
    {
        var store = host.App.Services.GetRequiredService<IWorkflowStore>();
        var flow = WorkflowId.From("WF-00000000000000000000000000007519");
        var spec = GraphFixtures.Spec([GraphFixtures.Trigger("start"), GraphFixtures.Notify("done", "done")], [GraphFixtures.Edge("start", "done")]);
        _ = (await store.Create(flow, WorkflowSlug.From("proof-gate"), spec, "test", ct)).Value;
        _ = (await store.Activate(flow, 1, ct)).Value;
        return (await mcp.Call("board_create", """{"name":"Gate Board"}""", ct)).StructuredContent!.Value.GetProperty("board").GetProperty("id").GetString()!;
    }

    private static async Task<string> Saved(GoldenHost host, string route, string body, CancellationToken ct)
    {
        var saved = await host.Http.Ask(Post(route, body, JobHost.Human(host)));
        Assert.True(saved.Status == HttpStatusCode.OK, saved.Body);
        await ViewScenarios.CatchUp(host, ct);
        return Id(saved.Body);
    }

    private static async Task RefusedBothWays(GoldenHost host, McpSession mcp, (string Route, string Body) http, (string Tool, string Arguments) tool, CancellationToken ct)
    {
        Assert.Equal(SindriErrors.AuthRefused.Code, (await host.Http.Ask(Post(http.Route, http.Body, ItemScenarios.Session("agent")))).Code);
        Refused(await mcp.Call(tool.Tool, tool.Arguments, ct));
    }

    private static void Refused(CallToolResult result)
    {
        Assert.Equal(true, result.IsError);
        Assert.Contains(SindriErrors.AuthRefused.Code, Text(result), StringComparison.Ordinal);
    }

    private static string Id(string body)
    {
        using var doc = JsonDocument.Parse(body);
        return doc.RootElement.GetProperty("binding").GetProperty("id").GetString()!;
    }

    private static string Text(CallToolResult result) => string.Concat(result.Content.OfType<TextContentBlock>().Select(static t => t.Text));
}
