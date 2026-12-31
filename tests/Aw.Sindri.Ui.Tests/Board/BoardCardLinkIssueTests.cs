using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>A card with no issue is linked to one from its detail panel (issue 5809).</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardLinkIssueTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_typed_number_links_the_issue_of_the_boards_repo()
    {
        var server = new FakeSindriApi();
        server.SeedBoards(new ComposedBoardView(
            new BoardRowView("brd_1", "Board", ["To Do"], "acme/api"),
            [BoardSamples.Card("crd_typed", "To Do", "Login times out")],
            [],
            LeftBehind: 0,
            BoardSamples.Github));
        var hub = new BoardHubViewModel(server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        await hub.Refresh(_url, Token);
        hub.SelectCard(hub.Columns[0].Cards.Single());
        Assert.True(hub.ShowLinkIssue);
        hub.IssueDraft = "#41";

        await hub.LinkIssue(Token);

        Assert.Equal(new LinkBoardCardBody("crd_typed", "evidence", "https://github.com/acme/api/issues/41"), Assert.Single(server.LinkedCards));
        Assert.Equal(string.Empty, hub.IssueDraft);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_answer_for_a_card_that_was_left_changes_nothing_on_the_open_one(bool refused)
    {
        var server = new FakeSindriApi();
        server.SeedBoards(new ComposedBoardView(
            new BoardRowView("brd_1", "Board", ["To Do"], "acme/api"),
            [BoardSamples.Card("crd_a", "To Do", "Login times out"), BoardSamples.Card("crd_b", "To Do", "Export is slow")],
            [],
            LeftBehind: 0,
            BoardSamples.Github));
        server.BoardWriteError = refused ? new Error("SND-CARD-001", ErrorKind.Conflict, "held by another card") : null;
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        server.HoldBoardCall("link crd_a", answer.Task);
        var hub = new BoardHubViewModel(server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        await hub.Refresh(_url, Token);
        hub.SelectCard(hub.Columns[0].Cards[0]);
        hub.IssueDraft = "#41";

        var sent = hub.LinkIssue(Token);
        await hub.LinkIssue(Token);   // a second press while the link is sent
        hub.SelectCard(hub.Columns[0].Cards[1]);
        hub.IssueDraft = "#43";
        answer.SetResult();
        await sent;

        Assert.Equal(("#43", string.Empty), (hub.IssueDraft, hub.IssueNote));
        Assert.Equal("crd_a", Assert.Single(server.LinkedCards).Card);
    }
}
