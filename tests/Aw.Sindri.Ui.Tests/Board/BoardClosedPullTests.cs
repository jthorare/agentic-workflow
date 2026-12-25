using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>A linked pull request with no state, on a board whose repo Sindri does read, is no longer open: the card says that and offers Start again.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardClosedPullTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ComposedBoardView Board(string pr, bool pullsRead)
    {
        var card = BoardSamples.Card("crd_1", "In Review", "Fix the login");
        return BoardSamples.Board([card with { Card = card.Card with { PrimaryPr = pr } }], [], leftBehind: 0, BoardSamples.Github) with { PullsRead = pullsRead };
    }

    private async Task<BoardHubViewModel> Shown(ComposedBoardView board)
    {
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        await Serve(hub, board);
        return hub;
    }

    private async Task Serve(BoardHubViewModel hub, ComposedBoardView board)
    {
        _server.SeedBoards(board);
        await hub.Refresh(_url, Token);
    }

    private static (string Note, bool Start) Drawn(BoardHubViewModel hub)
    {
        var card = hub.Columns.SelectMany(static column => column.Cards).Single();
        return (card.PrStateNote, card.ShowStart);
    }

    [Theory]
    [InlineData("acme/app#42", true, "PR no longer open", true)]
    [InlineData("acme/app#42", false, "PR state unknown", false)]
    [InlineData("acme/other#42", true, "PR state unknown", false)]
    public async Task A_linked_pull_request_is_closed_only_when_its_repo_is_read(string pr, bool pullsRead, string note, bool start)
    {
        var hub = await Shown(Board(pr, pullsRead));

        Assert.Equal((note, start), Drawn(hub));
    }

    [Fact]
    public async Task The_card_changes_when_the_same_board_is_read_for_the_first_time()
    {
        var hub = await Shown(Board("acme/app#42", pullsRead: false));

        await Serve(hub, Board("acme/app#42", pullsRead: true));

        Assert.Equal(("PR no longer open", true), Drawn(hub));
    }
}
