using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.Tests.Linear;

[Lane(TestLane.Unit)]
public sealed class LinearIssueSheetBoardTests
{
    private readonly LinearIssueSheetFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_ticket_goes_to_the_picked_boards_to_do()
    {
        _f.Server.SeedBoards(new ComposedBoardView(new BoardRowView("brd_bugs", "Bugs", ["Backlog", "To Do", "In Progress"]), [], [], LeftBehind: 0));
        var sheet = await _f.Opened("ENG-12", Token);

        await sheet.ListBoardsForIssue(Token);
        await sheet.AddToBoard(sheet.BoardChoices[0], Token);

        var added = Assert.Single(_f.Server.AddedCards);
        Assert.Equal(("brd_bugs", "ENG-12", "To Do", true), (added.Board, added.Title, added.Column, added.TitleMayNameIssue));
        Assert.Equal("ENG-12 is in To Do on Bugs.", sheet.BoardNote);
        Assert.Empty(sheet.BoardChoices);
    }

    [Fact]
    public async Task A_board_that_follows_my_tickets_is_not_offered()
    {
        _f.Server.SeedBoards(
            new ComposedBoardView(new BoardRowView("brd_bugs", "Bugs", ["Backlog", "To Do", "In Progress"]), [], [], LeftBehind: 0),
            new ComposedBoardView(new BoardRowView("brd_mine", "Mine", ["To Do"], Assignee: new BoardAssigneeView("acme")), [], [], LeftBehind: 0));
        var sheet = await _f.Opened("ENG-12", Token);

        await sheet.ListBoardsForIssue(Token);

        var board = Assert.Single(sheet.BoardChoices);
        Assert.Equal("Bugs", board.Name);
    }

    [Fact]
    public async Task A_refused_add_says_so_and_keeps_the_list()
    {
        _f.Server.SeedBoards(new ComposedBoardView(new BoardRowView("brd_bugs", "Bugs", ["Backlog", "To Do", "In Progress"]), [], [], LeftBehind: 0));
        var sheet = await _f.Opened("ENG-12", Token);
        await sheet.ListBoardsForIssue(Token);

        _f.Server.BoardWriteError = new Error("SND-BOARD-409", ErrorKind.Conflict, "no");
        await sheet.AddToBoard(sheet.BoardChoices[0], Token);

        Assert.NotEmpty(sheet.BoardNote);
        _ = Assert.Single(sheet.BoardChoices);
    }
}
