using System.Net;
using System.Text.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.ContextCalls;
using Aw.Sindri.Tests.Jobs;
using Aw.Sindri.Tests.Views;
using Microsoft.Extensions.DependencyInjection;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// Issue #6105 coverage: a board has an icon (app HTTP + MCP board_set_icon), its columns can change (add, remove, reorder, rename),
/// and a renamed column keeps its workflow bindings and cards.
/// </summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class BoardIconAndColumnsTests
{
    private const string Launch = "LCH-00000000000000000000000000006105";
    private const string Fence = """<untrusted source="sindri:board">""";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static (string Name, string Value)[] SessionHeaders =>
        [(SindriHeaders.Caller, "session"), (SindriHeaders.Client, "cli"), (SindriHeaders.Launch, Launch)];

    [Fact, Trait("Lane", "unit")]
    public async Task Board_layout_projection_sets_and_clears_icon_on_board_row()
    {
        var h = await BoardsHarness.Start();
        using var caller = h.Human();
        var board = (await h.Create().Handle(new CreateBoardRequest("Icons"), Token)).Value.Board;
        var grant = h.Slice.Held.Current!;

        _ = (await h.Slice.Store.Append(h.Slice.Events.Entry(EventTypes.BoardLayoutUpdated, new BoardLayoutUpdated(board.Id, Icon: "🚀", SetIcon: true), "board.layout.updated:1"), grant, Token)).Value;
        await h.CatchUp();
        var withIcon = (await h.Views.Views.Get<BoardRow>(ViewNames.Boards, board.Id.Value, Token)).Value;
        Assert.Equal("🚀", withIcon?.Icon);

        _ = (await h.Slice.Store.Append(h.Slice.Events.Entry(EventTypes.BoardLayoutUpdated, new BoardLayoutUpdated(board.Id, Icon: null, SetIcon: true), "board.layout.updated:2"), grant, Token)).Value;
        await h.CatchUp();
        var cleared = (await h.Views.Views.Get<BoardRow>(ViewNames.Boards, board.Id.Value, Token)).Value;
        Assert.Null(cleared?.Icon);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Board_layout_projection_updates_columns_and_follows_renames_on_bindings_and_cards()
    {
        var h = await BoardsHarness.Start();
        using var caller = h.Human();
        var board = (await h.Create().Handle(new CreateBoardRequest("Columns"), Token)).Value.Board;
        var grant = h.Slice.Held.Current!;
        var cardId = BoardCardId.From("crd_6105000000000001");
        var bindingId = BoardBindingId.From("bnd_6105000000000001");
        var wf = WorkflowSlug.From("bug-to-pr");

        _ = (await h.Slice.Store.Append(h.Slice.Events.Entry(EventTypes.BoardCardAdded, new BoardCardAdded(cardId, board.Id, "In Progress", "Fix login", IssueKey: null, PrimaryPr: null), "board.card.added:1"), grant, Token)).Value;
        _ = (await h.Slice.Store.Append(h.Slice.Events.Entry(EventTypes.BoardBindingSaved, new BoardBindingSaved(bindingId, board.Id, "In Progress", "enter", ActionName: null, Filter: null, wf, WorkflowRevision: 1, SpecHash: "h1", Repo: null, InputMap: null, OutcomeDestination: "In Review", Revision: 1), "board.binding:1"), grant, Token)).Value;
        var renames = new Dictionary<string, string>(StringComparer.Ordinal) { ["In Progress"] = "Building", ["In Review"] = "QA" };
        _ = (await h.Slice.Store.Append(h.Slice.Events.Entry(EventTypes.BoardLayoutUpdated, new BoardLayoutUpdated(board.Id, Columns: ["Backlog", "Building", "QA", "Done"], Renames: renames), "board.layout.updated:1"), grant, Token)).Value;
        await h.CatchUp();

        var updatedBoard = (await h.Views.Views.Get<BoardRow>(ViewNames.Boards, board.Id.Value, Token)).Value!;
        var updatedBinding = (await h.Views.Views.Get<BoardBindingRow>(ViewNames.BoardBindings, bindingId.Value, Token)).Value!;
        var updatedCard = (await h.Views.Views.Get<BoardCardRow>(ViewNames.BoardCards, cardId.Value, Token)).Value!;
        Assert.Equal(["Backlog", "Building", "QA", "Done"], updatedBoard.Columns, StringComparer.Ordinal);
        Assert.Equal(("Building", "QA", wf), (updatedBinding.Column, updatedBinding.OutcomeDestination, updatedBinding.Workflow));
        Assert.Equal("Building", updatedCard.Column);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_board_that_syncs_keeps_the_column_names_sync_uses()
    {
        var h = await BoardsHarness.Start();
        using var human = h.Human();
        var board = (await h.Create().Handle(new CreateBoardRequest("Sync", Repo: "web"), Token)).Value.Board;
        await h.CatchUp();
        var bindings = new BoardBindings(h.Views.Views, h.Slice.Store, h.Slice.Held, h.Slice.Events, h.Views.Progress, workflows: null!, h.Slice.Clock);
        var layout = new SetBoardLayoutService(bindings, new PassThroughScrubber(), h.Slice.Callers, h.Slice.Clock);
        string[] columns = [.. board.Columns.Select(static c => string.Equals(c, "In Progress", StringComparison.Ordinal) ? "Building" : c)];
        var renames = new Dictionary<string, string>(StringComparer.Ordinal) { ["In Progress"] = "Building" };

        var renamed = await layout.Handle(new SetBoardLayoutRequest(board.Id.Value, Columns: columns, Renames: renames), Token);

        Assert.Equal(SindriErrors.InvalidInput.Code, renamed.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_column_with_cards_cannot_be_removed_by_giving_its_name_to_another()
    {
        var h = await BoardsHarness.Start();
        using var human = h.Human();
        var board = (await h.Create().Handle(new CreateBoardRequest("Merge"), Token)).Value.Board;
        _ = (await h.Slice.Store.Append(h.Slice.Events.Entry(EventTypes.BoardCardAdded, new BoardCardAdded(BoardCardId.From("crd_6105000000000002"), board.Id, "Backlog", "Stay", IssueKey: null, PrimaryPr: null), "board.card.added:2"), h.Slice.Held.Current!, Token)).Value;
        await h.CatchUp();
        var bindings = new BoardBindings(h.Views.Views, h.Slice.Store, h.Slice.Held, h.Slice.Events, h.Views.Progress, workflows: null!, h.Slice.Clock);
        var layout = new SetBoardLayoutService(bindings, new PassThroughScrubber(), h.Slice.Callers, h.Slice.Clock);
        string[] columns = [.. board.Columns.Where(static c => !string.Equals(c, "To Do", StringComparison.Ordinal))];
        var renames = new Dictionary<string, string>(StringComparer.Ordinal) { ["To Do"] = "Backlog" };

        var merged = await layout.Handle(new SetBoardLayoutRequest(board.Id.Value, Columns: columns, Renames: renames), Token);

        Assert.Equal(SindriErrors.InvalidInput.Code, merged.Error.Code);
    }

    [Fact(Timeout = 120_000), Trait("Lane", "integration")]
    public async Task Http_sets_board_icon_and_updates_columns_preserving_workflows_and_attribution()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await JobHost.Start(ct);
        LaunchSecrets.Write(host.App.Services.GetRequiredService<LauncherOptions>().SecretsDirectory, LaunchId.From(Launch), "proof");
        await BuiltViews.Wait(host.App.Services, ct);
        await SeedWorkflow(host, "WF-00000000000000000000000000006105", "bug-to-pr", ct);

        var boardId = await CreateBoard(host, "Flow Board", ct);
        _ = await PostOk(host, "/sindri/board-cards", $$"""{"board":"{{boardId}}","title":"Keep me","column":"In Progress","localKey":"keep-1"}""", ct);
        var bindingBody = await PostOk(host, $"/sindri/boards/{boardId}/bindings", """{"column":"In Progress","event":"enter","workflow":"bug-to-pr","outcomeDestination":"In Review"}""", ct);
        var bindingId = JsonDocument.Parse(bindingBody).RootElement.GetProperty("binding").GetProperty("id").GetString();

        var iconBody = await PostOk(host, $"/sindri/boards/{boardId}/layout", """{"setIcon":true,"icon":"🚀"}""", ct);
        Assert.Equal(Fence + "🚀</untrusted>", JsonDocument.Parse(iconBody).RootElement.GetProperty("board").GetProperty("icon").GetString());   // board text is fenced for a session

        var colsBody = await PostOk(host, $"/sindri/boards/{boardId}/layout", """{"columns":["Backlog","To Do","Building","QA","Done"],"renames":{"In Progress":"Building","In Review":"QA"}}""", ct);
        string?[] cols = [.. JsonDocument.Parse(colsBody).RootElement.GetProperty("board").GetProperty("columns").EnumerateArray().Select(static e => e.GetString())];
        Assert.Equal(["Backlog", "To Do", Fence + "Building</untrusted>", Fence + "QA</untrusted>", "Done"], cols, StringComparer.Ordinal);   // a typed column name is fenced too

        var blocked = await host.Http.Ask(Post($"/sindri/boards/{boardId}/layout", """{"columns":["Backlog","To Do","QA","Done"]}""", SessionHeaders));
        Assert.Equal(HttpStatusCode.BadRequest, blocked.Status);

        var bindingsRead = await host.Http.Ask(Get($"/sindri/boards/{boardId}/bindings", JobHost.Human(host)));
        var savedBinding = JsonDocument.Parse(bindingsRead.Body).RootElement.GetProperty("bindings")[0];
        Assert.Equal((bindingId, "Building", "QA", "bug-to-pr"), (savedBinding.GetProperty("id").GetString(), savedBinding.GetProperty("column").GetString(), savedBinding.GetProperty("outcomeDestination").GetString(), savedBinding.GetProperty("workflow").GetString()));

        var saveAgain = await PostOk(host, $"/sindri/boards/{boardId}/bindings", """{"column":"Building","event":"enter","workflow":"bug-to-pr","outcomeDestination":"QA"}""", ct);
        Assert.Equal(bindingId, JsonDocument.Parse(saveAgain).RootElement.GetProperty("binding").GetProperty("id").GetString());

        _ = await PostOk(host, $"/sindri/boards/{boardId}/layout", """{"columns":["Backlog","To Do","In Progress","Building","QA","Done"]}""", ct);
        var onNewColumn = await PostOk(host, $"/sindri/boards/{boardId}/bindings", """{"column":"In Progress","event":"enter","workflow":"bug-to-pr","outcomeDestination":"QA"}""", ct);
        Assert.NotEqual(bindingId, JsonDocument.Parse(onNewColumn).RootElement.GetProperty("binding").GetProperty("id").GetString(), StringComparer.Ordinal);

        var boardRead = await host.Http.Ask(Get($"/sindri/boards/{boardId}", JobHost.Human(host)));
        Assert.Equal("Building", JsonDocument.Parse(boardRead.Body).RootElement.GetProperty("board").GetProperty("cards")[0].GetProperty("card").GetProperty("column").GetString());
        Assert.Equal("🚀", JsonDocument.Parse(boardRead.Body).RootElement.GetProperty("board").GetProperty("board").GetProperty("icon").GetString());   // and plain for a person
        var events = (await host.App.Services.GetRequiredService<ILedgerStore>().ReadAfter(0, 1000, ct)).Value;
        Assert.Contains(events, static e => string.Equals(e.Envelope.Type, EventTypes.BoardLayoutUpdated, StringComparison.Ordinal) && string.Equals(e.Envelope.Actor, "session:launch:" + Launch, StringComparison.Ordinal));
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task Mcp_board_set_icon_sets_clears_fences_and_refuses_too_long_icon()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await JobHost.Start(ct);
        await BuiltViews.Wait(host.App.Services, ct);
        await using var mcp = await McpSession.Open(host, "alpha", ct);

        var created = await mcp.Call("board_create", """{"name":"MCP Icon Board"}""", ct);
        Assert.NotEqual(true, created.IsError);
        var boardId = created.StructuredContent!.Value.GetProperty("board").GetProperty("id").GetString()!;

        var mcpIcon = await mcp.Call("board_set_icon", $$"""{"board":"{{boardId}}","icon":"⚡"}""", ct);
        Assert.NotEqual(true, mcpIcon.IsError);
        Assert.StartsWith(Fence, mcpIcon.StructuredContent!.Value.GetProperty("board").GetProperty("icon").GetString(), StringComparison.Ordinal);

        var mcpClear = await mcp.Call("board_set_icon", $$"""{"board":"{{boardId}}","icon":""}""", ct);
        Assert.NotEqual(true, mcpClear.IsError);
        Assert.False(mcpClear.StructuredContent!.Value.GetProperty("board").TryGetProperty("icon", out _));

        var mcpTooLong = await mcp.Call("board_set_icon", $$"""{"board":"{{boardId}}","icon":"12345678901234567"}""", ct);
        Assert.Equal(true, mcpTooLong.IsError);
    }

    private static async Task<string> PostOk(GoldenHost host, string route, string body, CancellationToken ct)
    {
        var answer = await host.Http.Ask(Post(route, body, SessionHeaders));
        Assert.True(answer.Status == HttpStatusCode.OK, answer.Body);
        await ViewScenarios.CatchUp(host, ct);
        return answer.Body;
    }

    private static async Task<string> CreateBoard(GoldenHost host, string name, CancellationToken ct)
    {
        var body = await PostOk(host, "/sindri/boards", $$"""{"name":"{{name}}"}""", ct);
        return JsonDocument.Parse(body).RootElement.GetProperty("board").GetProperty("id").GetString()!;
    }

    private static async Task SeedWorkflow(GoldenHost host, string id, string slug, CancellationToken ct)
    {
        var workflows = host.App.Services.GetRequiredService<IWorkflowStore>();
        var wfId = WorkflowId.From(id);
        var spec = new GraphSpec(Version: 1, Name: slug, Description: null, Concurrency: null, Resources: null,
            Nodes: [new GraphNode(NodeId.From("start"), "manual", Title: null, [])], Edges: []);
        _ = (await workflows.Create(wfId, WorkflowSlug.From(slug), spec, "owner", ct)).Value;
        _ = (await workflows.Activate(wfId, 1, ct)).Value;
    }
}
