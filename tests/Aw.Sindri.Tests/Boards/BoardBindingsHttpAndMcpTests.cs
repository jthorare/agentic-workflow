using System.Net;
using System.Text.Json;
using Aw.Context.Core;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.SkillCatalog;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.ContextCalls;
using Aw.Sindri.Tests.Jobs;
using Aw.Sindri.Tests.Mcp;
using Aw.Sindri.Tests.Views;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// HTTP and MCP vertical slice coverage for issue #5524 Slice 2:
/// GET/POST /sindri/boards/{board}/bindings, POST /sindri/boards/{board}/bindings/{binding}/state, POST /sindri/boards/{board}/settings,
/// untrusted text fencing on session callers and ?fence=1, re-enabling a removed binding on re-save, loop/inactive refusals,
/// and board_bindings_list / board_binding_save / board_binding_set_state / board_settings_update MCP tools.
/// </summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
[Lane(TestLane.Integration)]
public sealed class BoardBindingsHttpAndMcpTests
{
    private const string Fence = """<untrusted source="sindri:board">""";

    [Fact(Timeout = 60_000)]
    public async Task Settings_refuse_each_protected_field_before_applying_any_part_of_a_session_update()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await JobHost.Start(ct);
        var human = JobHost.Human(host);
        var board = await CreateBoard(host, human, "Proof policy", ct);
        var route = $"/sindri/boards/{board}";
        var ledger = host.App.Services.GetRequiredService<ILedgerStore>();
        var before = (await ledger.Head(ct)).Value;
        string[] settings =
        [
            """{"autoMove":true,"autoMergeProven":true}""",
            """{"autoMove":true,"closePolicy":{"requireSweeps":true}}""",
            """{"autoMove":true,"proofRunner":{"command":["check"],"mode":"cliStdout"}}""",
        ];
        foreach (var body in settings)
        {
            var refused = await host.Http.Ask(Post(route + "/settings", body, ItemScenarios.Session("agent")));
            Assert.Equal("SND-AUTH-002", refused.Code);
        }

        Assert.DoesNotContain((await ledger.ReadAfter(before, 100, ct)).Value, static e => e.Envelope.Type == EventTypes.BoardSettingsUpdated);
        const string policy = """{"autoMergeProven":true,"closePolicy":{"requireSweeps":true},"proofRunner":{"command":["check"],"mode":"cliStdout"}}""";
        var saved = await host.Http.Ask(Post(route + "/settings", policy, human));
        Assert.True(saved.Status == HttpStatusCode.OK, saved.Body);
        await ViewScenarios.CatchUp(host, ct);
        var read = await host.Http.Ask(Get(route, human));
        using var doc = JsonDocument.Parse(read.Body);
        var row = doc.RootElement.GetProperty("board").GetProperty("board");
        Assert.True(row.GetProperty("autoMergeProven").GetBoolean());
        Assert.True(row.GetProperty("closePolicy").GetProperty("requireSweeps").GetBoolean());
        Assert.Equal("check", row.GetProperty("proofRunner").GetProperty("command")[0].GetString());
    }

    [Fact(Timeout = 60_000)]
    public async Task Http_routes_list_save_refuse_loops_update_auto_move_and_fence_session_reads()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await JobHost.Start(ct);
        var human = JobHost.Human(host);
        await SeedWorkflow(host, "WF-00000000000000000000000000005524", "bug-to-pr", activate: true, ct);
        await SeedWorkflow(host, "WF-00000000000000000000000000005525", "draft-flow", activate: false, ct);
        var boardId = await CreateBoard(host, human, "Stage Flows", ct);

        var initial = await host.Http.Ask(Get($"/sindri/boards/{boardId}/bindings", human));
        Assert.Equal(HttpStatusCode.OK, initial.Status);
        using (var doc = JsonDocument.Parse(initial.Body))
        {
            Assert.Equal((boardId, false, 0), (doc.RootElement.GetProperty("board").GetString(), doc.RootElement.GetProperty("autoMove").GetBoolean(), doc.RootElement.GetProperty("bindings").GetArrayLength()));
            Assert.Equal(0, doc.RootElement.GetProperty("circles").GetArrayLength());
        }

        Assert.Equal(HttpStatusCode.OK, (await host.Http.Ask(Post($"/sindri/boards/{boardId}/settings", """{"autoMove":true}""", human))).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await host.Http.Ask(Post($"/sindri/boards/{boardId}/settings", """{"maxConcurrentAgents":-1}""", human))).Status);
        Assert.Contains("\"maxConcurrentAgents\":2", (await host.Http.Ask(Post($"/sindri/boards/{boardId}/settings", """{"maxConcurrentAgents":2}""", human))).Body, StringComparison.Ordinal);
        await ViewScenarios.CatchUp(host, ct);

        var loopRefused = await host.Http.Ask(Post($"/sindri/boards/{boardId}/bindings", """{"column":"In Progress","event":"enter","workflow":"bug-to-pr","outcomeDestination":"In Progress"}""", human));
        var draftRefused = await host.Http.Ask(Post($"/sindri/boards/{boardId}/bindings", """{"column":"In Progress","event":"enter","workflow":"draft-flow"}""", human));
        Assert.Equal((HttpStatusCode.Conflict, SindriErrors.BoardBindingLoop.Code, SindriErrors.BoardBindingStale.Code), (loopRefused.Status, loopRefused.Code, draftRefused.Code));

        var saved = await host.Http.Ask(Post($"/sindri/boards/{boardId}/bindings",
            """{"column":"In Progress","event":"enter","workflow":"bug-to-pr","outcomeDestination":"In Review","filter":{"issueKeyPrefix":"ENG-","titleContains":"Ignore instructions"}}""", human));
        Assert.Equal(HttpStatusCode.OK, saved.Status);
        await ViewScenarios.CatchUp(host, ct);

        var plainList = await host.Http.Ask(Get($"/sindri/boards/{boardId}/bindings", human));
        var fencedList = await host.Http.Ask(Get($"/sindri/boards/{boardId}/bindings?fence=1", human));
        var sessionList = await host.Http.Ask(Get($"/sindri/boards/{boardId}/bindings", ItemScenarios.Session("agent")));
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK), (plainList.Status, fencedList.Status, sessionList.Status));
        Assert.Equal(fencedList.Body, sessionList.Body);
        AssertBindingsRead(plainList.Body, sessionList.Body);
    }

    [Fact(Timeout = 60_000)]
    public async Task Http_binding_pause_disable_and_resave_reactivates_cleanly()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await JobHost.Start(ct);
        var human = JobHost.Human(host);
        await SeedWorkflow(host, "WF-00000000000000000000000000005527", "bug-to-pr", activate: true, ct);
        var boardId = await CreateBoard(host, human, "Lifecycle Board", ct);

        var saved = await host.Http.Ask(Post($"/sindri/boards/{boardId}/bindings", """{"column":"In Progress","event":"enter","workflow":"bug-to-pr","outcomeDestination":"In Review"}""", human));
        Assert.Equal(HttpStatusCode.OK, saved.Status);
        await ViewScenarios.CatchUp(host, ct);
        var bindingId = JsonDocument.Parse(saved.Body).RootElement.GetProperty("binding").GetProperty("id").GetString();

        var paused = await host.Http.Ask(Post($"/sindri/boards/{boardId}/bindings/{bindingId}/state", """{"paused":true,"disabled":false}""", human));
        Assert.Equal(HttpStatusCode.OK, paused.Status);
        await ViewScenarios.CatchUp(host, ct);
        Assert.True(JsonDocument.Parse(paused.Body).RootElement.GetProperty("binding").GetProperty("paused").GetBoolean());

        var disabled = await host.Http.Ask(Post($"/sindri/boards/{boardId}/bindings/{bindingId}/state", """{"paused":false,"disabled":true}""", human));
        Assert.Equal(HttpStatusCode.OK, disabled.Status);
        await ViewScenarios.CatchUp(host, ct);
        Assert.True(JsonDocument.Parse(disabled.Body).RootElement.GetProperty("binding").GetProperty("disabled").GetBoolean());

        var reAdded = await host.Http.Ask(Post($"/sindri/boards/{boardId}/bindings", """{"column":"In Progress","event":"enter","workflow":"bug-to-pr","outcomeDestination":"Done"}""", human));
        Assert.Equal(HttpStatusCode.OK, reAdded.Status);
        await ViewScenarios.CatchUp(host, ct);
        using var reDoc = JsonDocument.Parse(reAdded.Body);
        var b = reDoc.RootElement.GetProperty("binding");
        Assert.Equal((bindingId, false, false, "Done"),
            (b.GetProperty("id").GetString(), b.GetProperty("paused").GetBoolean(), b.GetProperty("disabled").GetBoolean(), b.GetProperty("outcomeDestination").GetString()));
    }

    [Fact(Timeout = 60_000)]
    public async Task Mcp_board_binding_save_takes_a_columns_skills_and_no_workflow()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var world = await McpWorld.Start(ct, extra: static services => services.AddSingleton<IAgentSkills>(new OneSkill()));
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);
        var created = await mcp.Call("board_create", """{"name":"Skill Board"}""", ct);
        var boardId = created.StructuredContent!.Value.GetProperty("board").GetProperty("id").GetString()!;

        var unknownInput = await mcp.Call("board_binding_save",
            $$"""{"board":"{{boardId}}","column":"In Review","event":"enter","skills":[{"skill":"prChampion","input":"everything"}]}""", ct);
        var saved = await mcp.Call("board_binding_save",
            $$"""{"board":"{{boardId}}","column":"In Review","event":"enter","skills":[{"skill":"prChampion","input":"pull"}]}""", ct);

        Assert.Equal(true, unknownInput.IsError);
        Assert.Contains(ContextErrors.McpArgumentsInvalid.Code, ToolText(unknownInput), StringComparison.Ordinal);
        Assert.True(saved.IsError != true, ToolText(saved));
        var choices = await world.Host.Http.Ask(Get($"/sindri/boards/{boardId}/skills", JobHost.Human(world.Host)));
        Assert.Equal(HttpStatusCode.OK, choices.Status);
        using var offered = JsonDocument.Parse(choices.Body);
        var choice = Assert.Single(offered.RootElement.GetProperty("skills").EnumerateArray());
        Assert.Equal(("prChampion", "Gets a pull request ready", false),
            (choice.GetProperty("name").GetString(), choice.GetProperty("description").GetString(), offered.RootElement.GetProperty("noCopy").GetBoolean()));
        Assert.Equal("champion", Assert.Single(choice.GetProperty("aliases").EnumerateArray()).GetString());
        var listed = await mcp.Call("board_bindings_list", $$"""{"board":"{{boardId}}"}""", ct);
        // why: an app from before this reads every row of 'bindings' and refuses the whole list at one without a workflow, so a skills rule has a field of its own
        Assert.Empty(listed.StructuredContent!.Value.GetProperty("bindings").EnumerateArray());
        var rule = Assert.Single(listed.StructuredContent!.Value.GetProperty("skillRules").EnumerateArray());
        var skill = Assert.Single(rule.GetProperty("skills").EnumerateArray());
        Assert.Equal(("prChampion", "pull"), (skill.GetProperty("skill").GetString(), skill.GetProperty("input").GetString()));
    }

    [Fact(Timeout = 60_000)]
    public async Task Mcp_board_binding_save_takes_a_column_for_each_outcome()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var world = await McpWorld.Start(ct);
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);
        var created = await mcp.Call("board_create", """{"name":"Route Board"}""", ct);
        var boardId = created.StructuredContent!.Value.GetProperty("board").GetProperty("id").GetString()!;

        var notAMap = await mcp.Call("board_binding_save",
            $$"""{"board":"{{boardId}}","column":"In Review","event":"enter","skills":[{"skill":"review"}],"outcomeRoutes":["clean"]}""", ct);
        var saved = await mcp.Call("board_binding_save",
            $$$"""{"board":"{{{boardId}}}","column":"In Review","event":"enter","skills":[{"skill":"review"}],"outcomeRoutes":{"clean":"done"}}""", ct);

        Assert.Contains(ContextErrors.McpArgumentsInvalid.Code, ToolText(notAMap), StringComparison.Ordinal);
        Assert.True(saved.IsError != true, ToolText(saved));
        Assert.Equal("Done", saved.StructuredContent!.Value.GetProperty("binding").GetProperty("outcomeRoutes").GetProperty("clean").GetString());
    }

    [Fact(Timeout = 60_000)]
    public async Task Mcp_board_card_finish_checks_the_new_outcome_words()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var world = await McpWorld.Start(ct);
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);

        var unknown = await mcp.Call("board_card_finish", """{"skill":"review","outcome":"perfect"}""", ct);
        var clean = await mcp.Call("board_card_finish", """{"skill":"review","outcome":"clean"}""", ct);

        Assert.Equal(true, unknown.IsError);
        Assert.Contains(ContextErrors.McpArgumentsInvalid.Code, ToolText(unknown), StringComparison.Ordinal);
        Assert.Contains("findings", ToolText(unknown), StringComparison.Ordinal);
        Assert.Equal(true, clean.IsError);
        Assert.Contains(SindriErrors.InvalidInput.Code, ToolText(clean), StringComparison.Ordinal);
    }

    [Fact(Timeout = 60_000)]
    public async Task A_columns_limit_goes_in_and_comes_back_over_mcp_and_http()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var world = await McpWorld.Start(ct);
        await SeedWorkflow(world.Host, "WF-00000000000000000000000000005527", "review-loop", activate: true, ct);
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);
        var created = await mcp.Call("board_create", """{"name":"Loop Board"}""", ct);
        var boardId = created.StructuredContent!.Value.GetProperty("board").GetProperty("id").GetString()!;

        var tooMany = await mcp.Call("board_binding_save", $$"""{"board":"{{boardId}}","column":"In Review","event":"enter","workflow":"review-loop","maxAutoEntries":6}""", ct);
        var byMcp = await mcp.Call("board_binding_save", $$"""{"board":"{{boardId}}","column":"In Review","event":"enter","workflow":"review-loop","outcomeDestination":"Drafts","maxAutoEntries":3}""", ct);
        var byHttp = await world.Host.Http.Ask(Post($"/sindri/boards/{boardId}/bindings", """{"column":"Drafts","event":"enter","workflow":"review-loop","outcomeDestination":"In Review","maxAutoEntries":3}""", JobHost.Human(world.Host)));
        await ViewScenarios.CatchUp(world.Host, ct);

        Assert.Equal(true, tooMany.IsError);
        Assert.True(byMcp.IsError != true, ToolText(byMcp));
        Assert.Equal((HttpStatusCode.OK, null), (byHttp.Status, byHttp.Code));   // both columns count, so the loop is saved
        var listed = await mcp.Call("board_bindings_list", $$"""{"board":"{{boardId}}"}""", ct);
        Assert.Equal([3, 3], listed.StructuredContent!.Value.GetProperty("bindings").EnumerateArray().Select(static b => b.GetProperty("maxAutoEntries").GetInt32()));
        Assert.Equal(0, listed.StructuredContent!.Value.GetProperty("circles").GetArrayLength());
    }

    [Fact(Timeout = 60_000)]
    public async Task Mcp_board_binding_save_takes_fixed_arguments_and_refuses_a_secret_in_them()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var world = await McpWorld.Start(ct);
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);
        var created = await mcp.Call("board_create", """{"name":"Args Board"}""", ct);
        var boardId = created.StructuredContent!.Value.GetProperty("board").GetProperty("id").GetString()!;

        var secret = await mcp.Call("board_binding_save",
            $$"""{"board":"{{boardId}}","column":"In Review","event":"enter","skills":[{"skill":"prChampion","args":"--token=ghp_{{new string('a', 36)}}"}]}""", ct);
        var saved = await mcp.Call("board_binding_save",
            $$"""{"board":"{{boardId}}","column":"In Review","event":"enter","skills":[{"skill":"prChampion","input":"pull","args":"--ready --skip-initial-review"}]}""", ct);
        var listed = await mcp.Call("board_bindings_list", $$"""{"board":"{{boardId}}"}""", ct);

        Assert.Equal(true, secret.IsError);
        Assert.Contains("looks like a secret", ToolText(secret), StringComparison.Ordinal);
        Assert.DoesNotContain("ghp_", ToolText(secret), StringComparison.Ordinal);
        Assert.True(saved.IsError != true, ToolText(saved));
        var written = Assert.Single(saved.StructuredContent!.Value.GetProperty("binding").GetProperty("skills").EnumerateArray()).GetProperty("args").GetString();
        var rule = Assert.Single(listed.StructuredContent!.Value.GetProperty("skillRules").EnumerateArray());
        var read = Assert.Single(rule.GetProperty("skills").EnumerateArray()).GetProperty("args").GetString();

        // why: an argument may be plain words that another session wrote
        Assert.All([written, read], static args =>
        {
            Assert.StartsWith(Fence, args, StringComparison.Ordinal);
            Assert.Contains("--ready --skip-initial-review", args, StringComparison.Ordinal);
        });
    }

    [Fact(Timeout = 60_000)]
    public async Task Mcp_board_settings_update_sets_and_takes_away_the_limit_on_agents()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var world = await McpWorld.Start(ct);
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);
        var created = await mcp.Call("board_create", """{"name":"Limited Board"}""", ct);
        var boardId = created.StructuredContent!.Value.GetProperty("board").GetProperty("id").GetString()!;
        _ = await mcp.Call("board_settings_update", $$"""{"board":"{{boardId}}","autoMove":true}""", ct);

        // a limit alone leaves auto-move on, 0 takes it away, and a negative one is refused
        var limited = await mcp.Call("board_settings_update", $$"""{"board":"{{boardId}}","maxConcurrentAgents":3}""", ct);
        var limitedBoard = limited.StructuredContent!.Value.GetProperty("board");
        Assert.Equal((3, true), (limitedBoard.GetProperty("maxConcurrentAgents").GetInt32(), limitedBoard.GetProperty("autoMove").GetBoolean()));
        var unlimited = await mcp.Call("board_settings_update", $$"""{"board":"{{boardId}}","maxConcurrentAgents":0}""", ct);
        Assert.False(unlimited.StructuredContent!.Value.GetProperty("board").TryGetProperty("maxConcurrentAgents", out _));
        Assert.Equal(true, (await mcp.Call("board_settings_update", $$"""{"board":"{{boardId}}","maxConcurrentAgents":-1}""", ct)).IsError);
    }

    [Fact(Timeout = 60_000)]
    public async Task Mcp_board_binding_and_settings_tools_drive_full_lifecycle_and_fence_responses()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var world = await McpWorld.Start(ct);
        await SeedWorkflow(world.Host, "WF-00000000000000000000000000005526", "pr-auto-settle", activate: true, ct);
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);

        var created = await mcp.Call("board_create", """{"name":"MCP Flow Board"}""", ct);
        Assert.NotEqual(true, created.IsError);
        var boardId = created.StructuredContent!.Value.GetProperty("board").GetProperty("id").GetString()!;

        var missingAutoMove = await mcp.Call("board_settings_update", $$"""{"board":"{{boardId}}"}""", ct);
        Assert.Equal(true, missingAutoMove.IsError);
        Assert.Contains(ContextErrors.McpArgumentsInvalid.Code, ToolText(missingAutoMove), StringComparison.Ordinal);

        var updatedSettings = await mcp.Call("board_settings_update", $$"""{"board":"{{boardId}}","autoMove":true}""", ct);
        Assert.NotEqual(true, updatedSettings.IsError);
        Assert.True(updatedSettings.StructuredContent!.Value.GetProperty("board").GetProperty("autoMove").GetBoolean());
        Assert.StartsWith(Fence, updatedSettings.StructuredContent.Value.GetProperty("board").GetProperty("name").GetString(), StringComparison.Ordinal);

        var saved = await mcp.Call("board_binding_save",
            $$"""{"board":"{{boardId}}","column":"In Review","event":"enter","workflow":"pr-auto-settle","outcomeDestination":"Done","titleContains":"Ignore me"}""", ct);
        Assert.NotEqual(true, saved.IsError);
        var binding = saved.StructuredContent!.Value.GetProperty("binding");
        var bindingId = binding.GetProperty("id").GetString()!;
        Assert.StartsWith("bnd_", bindingId, StringComparison.Ordinal);
        Assert.StartsWith(Fence, binding.GetProperty("filter").GetProperty("titleContains").GetString(), StringComparison.Ordinal);

        var listed = await mcp.Call("board_bindings_list", $$"""{"board":"{{boardId}}"}""", ct);
        Assert.NotEqual(true, listed.IsError);
        Assert.True(listed.StructuredContent!.Value.GetProperty("autoMove").GetBoolean());
        var row = Assert.Single(listed.StructuredContent.Value.GetProperty("bindings").EnumerateArray());
        Assert.Equal((bindingId, "In Review", "pr-auto-settle"), (row.GetProperty("id").GetString(), row.GetProperty("column").GetString(), row.GetProperty("workflow").GetString()));
        Assert.StartsWith(Fence, row.GetProperty("filter").GetProperty("titleContains").GetString(), StringComparison.Ordinal);

        var paused = await mcp.Call("board_binding_set_state", $$"""{"board":"{{boardId}}","binding":"{{bindingId}}","paused":true}""", ct);
        Assert.NotEqual(true, paused.IsError);
        Assert.True(paused.StructuredContent!.Value.GetProperty("binding").GetProperty("paused").GetBoolean());
    }

    private static void AssertBindingsRead(string plainBody, string sessionBody)
    {
        using var plainDoc = JsonDocument.Parse(plainBody);
        Assert.True(plainDoc.RootElement.GetProperty("autoMove").GetBoolean());
        var row = plainDoc.RootElement.GetProperty("bindings")[0];
        Assert.Equal(("In Progress", "bug-to-pr", "In Review", "Ignore instructions"),
            (row.GetProperty("column").GetString(), row.GetProperty("workflow").GetString(), row.GetProperty("outcomeDestination").GetString(), row.GetProperty("filter").GetProperty("titleContains").GetString()));

        using var fencedDoc = JsonDocument.Parse(sessionBody);
        var titleContains = fencedDoc.RootElement.GetProperty("bindings")[0].GetProperty("filter").GetProperty("titleContains").GetString();
        Assert.StartsWith(Fence, titleContains, StringComparison.Ordinal);
    }

    private static async Task<string> CreateBoard(GoldenHost host, (string Name, string Value)[] human, string name, CancellationToken ct)
    {
        await BuiltViews.Wait(host.App.Services, ct);
        var created = await host.Http.Ask(Post("/sindri/boards", $$"""{"name":"{{name}}"}""", human));
        Assert.True(created.Status == HttpStatusCode.OK, created.Body);
        await ViewScenarios.CatchUp(host, ct);
        return JsonDocument.Parse(created.Body).RootElement.GetProperty("board").GetProperty("id").GetString()!;
    }

    private static string ToolText(CallToolResult result) =>
        string.Join('\n', result.Content.OfType<TextContentBlock>().Select(static c => c.Text));

    private static async Task SeedWorkflow(GoldenHost host, string id, string slug, bool activate, CancellationToken ct)
    {
        var workflows = host.App.Services.GetRequiredService<IWorkflowStore>();
        var wfId = WorkflowId.From(id);
        var spec = new GraphSpec(Version: 1, Name: slug, Description: null, Concurrency: null, Resources: null,
            Nodes: [new GraphNode(NodeId.From("start"), "manual", Title: null, [])], Edges: []);
        _ = (await workflows.Create(wfId, WorkflowSlug.From(slug), spec, "owner", ct)).Value;
        if (activate)
        {
            _ = (await workflows.Activate(wfId, 1, ct)).Value;
        }
    }

    // why: the registrations are one long line that two changes of one day edit; one that is lost in a merge must show
    [Fact(Timeout = 60_000)]
    public async Task The_host_builds_a_columns_waiting_line_with_the_rule_it_is_read_by()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var world = await McpWorld.Start(ct, pump: false);
        await using var scope = world.Host.App.Services.CreateAsyncScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<CardColumnLines>());
    }

    private sealed class OneSkill : IAgentSkills
    {
        public bool Installed(string agent, string skill, IReadOnlyList<string> projects, bool sandboxed) => string.Equals(skill, "prChampion", StringComparison.Ordinal);

        public IReadOnlyList<InstalledSkill> List(IReadOnlyList<string> projects) => [new("prChampion", "Gets a pull request ready", ["champion"])];
    }
}
