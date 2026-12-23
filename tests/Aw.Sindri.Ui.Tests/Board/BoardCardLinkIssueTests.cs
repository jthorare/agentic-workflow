using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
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
}
