using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>A card made from a GitHub issue opens that issue (issue 7160). The card holds only 'GH-34'; the repository is the board's.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardIssueLinkTests
{
    private const string Issue = "https://github.com/acme/app/issues/34";
    private const string OpenIssue = "Open issue";

    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();
    private readonly FakeLauncher _launcher = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_arrow_of_a_card_with_an_issue_and_no_pull_request_opens_the_issue()
    {
        var card = await Shown("GH-34");

        Assert.Equal((Issue, Issue), (card.IssueLink?.AbsoluteUri, card.CornerLink?.AbsoluteUri));
        Assert.True(await card.OpenCornerLink(Token));
        Assert.Equal([Issue], _launcher.Opened);
    }

    [Fact]
    public async Task The_menu_opens_the_issue()
    {
        var card = await Shown("GH-34");

        var open = Assert.Single(card.QuickActionMenuItems, static a => string.Equals(a.Label, OpenIssue, StringComparison.Ordinal));
        await card.ExecuteQuickActionAsync(open, Token);

        Assert.Equal([Issue], _launcher.Opened);
    }

    [Fact]
    public async Task A_card_with_a_pull_request_keeps_its_arrow_for_that_and_still_opens_the_issue()
    {
        var card = await Shown("GH-34", pull: true);

        Assert.True(await card.OpenCornerLink(Token));
        Assert.True(await card.OpenIssue(Token));

        Assert.Equal(["https://github.com/acme/app/pull/42", Issue], _launcher.Opened);
    }

    [Theory]
    [InlineData("TRL-34", "acme/app")]
    [InlineData("x#3", "acme/app")]
    [InlineData("GH-34", null)]
    [InlineData("GH-34", "acme/app/../evil")]
    [InlineData(null, "acme/app")]
    public async Task No_link_is_offered_when_the_issue_s_page_is_not_known(string? key, string? repo)
    {
        var card = await Shown(key, repo);

        Assert.Null(card.IssueLink);
        Assert.Null(card.CornerLink);
        Assert.False(await card.OpenIssue(Token));
        Assert.DoesNotContain(card.QuickActionMenuItems, static a => string.Equals(a.Label, OpenIssue, StringComparison.Ordinal));
        Assert.Empty(_launcher.Opened);
    }

    [Fact]
    public async Task A_link_that_the_system_refuses_says_so_on_the_card()
    {
        var card = await Shown("GH-34");
        _launcher.Refuse = true;

        Assert.False(await card.OpenIssue(Token));

        Assert.Equal(Labels.BoardLinkRefused, card.NoteText);
    }

    [Fact]
    public async Task The_link_follows_the_board_s_repository_when_the_card_itself_did_not_change()
    {
        var hub = await Hub("GH-34", "acme/app", pull: false);
        var card = hub.Columns.SelectMany(static c => c.Cards).Single();

        Seed("GH-34", "acme/web", pull: false);
        await hub.Refresh(_url, Token);

        Assert.Equal("https://github.com/acme/web/issues/34", card.IssueLink?.AbsoluteUri);
    }

    [Theory]
    [InlineData("GH-34", "acme/app", "Open issue #34 on GitHub")]
    [InlineData("ENG-123", "acme/app", "Open issue ENG-123")]
    [InlineData("TRL-34", "acme/app", "Open issue TRL-34")]
    [InlineData("GH-34", null, "Open issue #34")]
    [InlineData("GH-34", "acme/app/../evil", "Open issue #34")]
    [InlineData("#abc", "acme/app", "Open issue #abc")]
    [InlineData(null, "acme/app", "")]
    public async Task The_issue_accessible_name_says_on_GitHub_only_for_GitHub_issue_links(string? key, string? repo, string expected)
    {
        var card = await Shown(key, repo);

        Assert.Equal(expected, card.OpenIssueName);
        Assert.Equal(expected, card.CornerLinkText);
    }

    [Theory]
    [InlineData("#34", "https://github.com/acme/app/issues/34", "Open issue #34 on GitHub")]
    [InlineData("#34", "https://www.github.com/acme/app/issues/34", "Open issue #34 on GitHub")]
    [InlineData("ENG-123", "https://linear.app/acme/issue/ENG-123", "Open issue ENG-123")]
    [InlineData("ENG-123", null, "Open issue ENG-123")]
    [InlineData("#34", null, "Open issue #34")]
    [InlineData("", "https://github.com/acme/app/issues/34", "")]
    public void Board_open_issue_name_requires_a_GitHub_link_to_name_GitHub(string tag, string? page, string expected)
    {
        var link = page is null ? null : new Uri(page);

        Assert.Equal(expected, Labels.BoardOpenIssueName(tag, link));
    }

    private async Task<BoardCardViewModel> Shown(string? key, string? repo = "acme/app", bool pull = false) =>
        (await Hub(key, repo, pull)).Columns.SelectMany(static c => c.Cards).Single();

    private async Task<BoardHubViewModel> Hub(string? key, string? repo, bool pull)
    {
        Seed(key, repo, pull);
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), _launcher);
        await hub.Refresh(_url, Token);
        return hub;
    }

    private void Seed(string? key, string? repo, bool pull)
    {
        var card = BoardSamples.Card("crd_1", "In Progress", "Fix the login", pull ? BoardSamples.Pr(42) : null, issue: key);
        var board = BoardSamples.Board([card], [], leftBehind: 0, BoardSamples.Github);
        _server.SeedBoards(board with { Board = board.Board with { Repo = repo } });
    }
}
