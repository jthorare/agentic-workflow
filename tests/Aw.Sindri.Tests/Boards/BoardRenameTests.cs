using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.ContextCalls;
using Aw.Sindri.Tests.Jobs;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A board can be renamed (issue 6105), by a person or an agent, and never to a name another board of its repo holds.</summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class BoardRenameTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task A_board_is_renamed()
    {
        var h = await BoardCardsHarness.Start();

        var renamed = await Rename(h, BoardCardsHarness.Work, "Platform");

        Assert.Equal("Platform", renamed.Value.Board.Name);
        Assert.Equal("Platform", (await Read(h, BoardCardsHarness.Work)).Name);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("bugs")]
    [InlineData("Bugs")]
    public async Task A_name_another_board_holds_is_refused(string taken)
    {
        var h = await BoardCardsHarness.Start();

        var renamed = await Rename(h, BoardCardsHarness.Work, taken);

        Assert.Equal(SindriErrors.BoardNameTaken.Code, renamed.Error.Code);
        Assert.Equal("Work", (await Read(h, BoardCardsHarness.Work)).Name);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_board_keeps_its_own_name_in_another_case()
    {
        var h = await BoardCardsHarness.Start();

        var renamed = await Rename(h, BoardCardsHarness.Work, "WORK");

        Assert.Equal("WORK", renamed.Value.Board.Name);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("")]
    [InlineData("two\nlines")]
    public async Task A_name_that_is_not_one_line_of_text_is_refused(string name)
    {
        var h = await BoardCardsHarness.Start();

        var renamed = await Rename(h, BoardCardsHarness.Work, name);

        Assert.Equal(SindriErrors.InvalidInput.Code, renamed.Error.Code);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("Triage")]
    [InlineData("TRIAGE")]
    public async Task No_other_board_takes_the_name_Triage(string name)
    {
        var h = await BoardCardsHarness.Start();

        var renamed = await Rename(h, BoardCardsHarness.Work, name);

        Assert.Equal(SindriErrors.InvalidInput.Code, renamed.Error.Code);
        Assert.Equal("Work", (await Read(h, BoardCardsHarness.Work)).Name);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_triage_board_keeps_its_name_because_triage_finds_it_by_it()
    {
        var h = await BoardCardsHarness.Start();
        var triage = BoardId.From("brd-triage");
        await h.Record(EventTypes.BoardCreated, new BoardCreated(triage, "Triage", DefaultBoard.Columns, Repo: null), "board.created:" + triage.Value);

        var renamed = await Rename(h, triage, "Inbox");
        var cased = await Rename(h, triage, "TRIAGE");

        Assert.Equal(SindriErrors.InvalidInput.Code, renamed.Error.Code);
        Assert.Contains("stays Triage", renamed.Error.Message, StringComparison.Ordinal);
        Assert.Equal("TRIAGE", cased.Value.Board.Name);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_assigned_to_me_board_is_told_why_it_cannot_be_Triage()
    {
        var h = await BoardCardsHarness.Start();
        await h.Record(EventTypes.BoardAssigneeSet, new BoardAssigneeSet(BoardCardsHarness.Work, new BoardAssignee("acme", "viewer-1", "ACM")), "board.assignee.set:" + BoardCardsHarness.Work.Value);

        var renamed = await Rename(h, BoardCardsHarness.Work, "Triage");

        Assert.Equal(SindriErrors.InvalidInput.Code, renamed.Error.Code);
        Assert.Contains("Assigned to me", renamed.Error.Message, StringComparison.Ordinal);
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task Mcp_board_layout_update_renames_a_board()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await JobHost.Start(ct);
        await BuiltViews.Wait(host.App.Services, ct);
        await using var mcp = await McpSession.Open(host, "alpha", ct);
        var created = await mcp.Call("board_create", """{"name":"Before"}""", ct);
        var board = created.StructuredContent!.Value.GetProperty("board").GetProperty("id").GetString()!;

        var updated = await mcp.Call("board_layout_update", $$"""{"board":"{{board}}","name":"After"}""", ct);

        Assert.NotEqual(true, updated.IsError);
        Assert.Contains("After", updated.StructuredContent!.Value.GetProperty("board").GetProperty("name").GetString(), StringComparison.Ordinal);
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task Mcp_board_layout_update_renames_a_column()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await JobHost.Start(ct);
        await BuiltViews.Wait(host.App.Services, ct);
        await using var mcp = await McpSession.Open(host, "alpha", ct);
        var created = await mcp.Call("board_create", """{"name":"Before"}""", ct);
        var board = created.StructuredContent!.Value.GetProperty("board").GetProperty("id").GetString()!;

        var half = await mcp.Call("board_layout_update", $$"""{"board":"{{board}}","rename_column":"To Do"}""", ct);
        var otherHalf = await mcp.Call("board_layout_update", $$"""{"board":"{{board}}","to":"Next"}""", ct);
        var unknown = await mcp.Call("board_layout_update", $$"""{"board":"{{board}}","rename_column":"Nowhere","to":"Next"}""", ct);
        var updated = await mcp.Call("board_layout_update", $$"""{"board":"{{board}}","rename_column":"To Do","to":"Next"}""", ct);

        Assert.True(half.IsError);
        Assert.True(otherHalf.IsError);
        Assert.True(unknown.IsError);
        Assert.NotEqual(true, updated.IsError);
        var columns = updated.StructuredContent!.Value.GetProperty("board").GetProperty("columns").EnumerateArray().Select(static c => c.GetString()!).ToList();
        Assert.Contains(columns, static c => c.Contains("Next", StringComparison.Ordinal));
        Assert.DoesNotContain(columns, static c => c.Contains("To Do", StringComparison.Ordinal));
    }

    private static Task<Result<BoardSettingsResponse>> Rename(BoardCardsHarness h, BoardId board, string name) => Write(h, new SetBoardLayoutRequest(board.Value, Name: name));

    private static async Task<Result<BoardSettingsResponse>> Write(BoardCardsHarness h, SetBoardLayoutRequest request)
    {
        var bindings = new BoardBindings(h.Boards.Views.Views, h.Boards.Slice.Store, h.Boards.Slice.Held, h.Boards.Slice.Events, h.Progress(), workflows: null!, h.Boards.Slice.Clock);
        Result<BoardSettingsResponse> renamed;
        using (h.Boards.Human())
        {
            var layout = new SetBoardLayoutService(bindings, new PassThroughScrubber(), h.Boards.Slice.Callers, h.Boards.Slice.Clock);
            renamed = await layout.Handle(request, Token);
        }

        await h.Boards.CatchUp();
        return renamed;
    }

    private static async Task<BoardRow> Read(BoardCardsHarness h, BoardId board) =>
        (await h.Boards.Views.Views.Get<BoardRow>(ViewNames.Boards, board.Value, Token)).Value!;
}
