using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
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

    [Fact, Trait("Lane", "unit")]
    public async Task The_triage_board_keeps_its_name_because_triage_finds_it_by_it()
    {
        var h = await BoardCardsHarness.Start();
        Assert.True((await Rename(h, BoardCardsHarness.Work, "Triage")).IsSuccess);

        var renamed = await Rename(h, BoardCardsHarness.Work, "Inbox");
        var cased = await Rename(h, BoardCardsHarness.Work, "TRIAGE");

        Assert.Equal(SindriErrors.InvalidInput.Code, renamed.Error.Code);
        Assert.Contains("Triage", renamed.Error.Message, StringComparison.Ordinal);
        Assert.Equal("TRIAGE", cased.Value.Board.Name);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Renames_without_the_columns_are_refused_and_the_name_is_not_changed()
    {
        var h = await BoardCardsHarness.Start();

        var renamed = await Write(h, new SetBoardLayoutRequest(BoardCardsHarness.Work.Value, Renames: new Dictionary<string, string>(StringComparer.Ordinal) { ["In Progress"] = "Building" }, Name: "Platform"));

        Assert.Equal(SindriErrors.InvalidInput.Code, renamed.Error.Code);
        Assert.Equal("Work", (await Read(h, BoardCardsHarness.Work)).Name);
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task Mcp_board_layout_update_renames_a_board_and_its_columns()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await JobHost.Start(ct);
        await BuiltViews.Wait(host.App.Services, ct);
        await using var mcp = await McpSession.Open(host, "alpha", ct);
        var created = await mcp.Call("board_create", """{"name":"Before"}""", ct);
        var board = created.StructuredContent!.Value.GetProperty("board").GetProperty("id").GetString()!;

        var updated = await mcp.Call("board_layout_update", $$$"""{"board":"{{{board}}}","name":"After","columns":["Backlog","To Do","Building","In Review","Done","Drafts"],"renames":{"In Progress":"Building"}}""", ct);

        Assert.NotEqual(true, updated.IsError);
        var written = updated.StructuredContent!.Value.GetProperty("board");
        Assert.Contains("After", written.GetProperty("name").GetString(), StringComparison.Ordinal);
        Assert.Contains(written.GetProperty("columns").EnumerateArray(), static c => c.GetString()!.Contains("Building", StringComparison.Ordinal));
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
