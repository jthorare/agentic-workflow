using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>A card with no pull request is linked to one from its detail panel (issue 6316).</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardLinkPrTests
{
    private const string Unread = "This is no pull request: type owner/name#42 or paste its GitHub address.";
    private const string NoRepo = "This board names no repository: type owner/name#42 or paste the pull request's GitHub address.";

    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("acme/web#42", "acme/web#42")]
    [InlineData("  acme/web#42 ", "acme/web#42")]
    [InlineData("acme/web.site_2#42", "acme/web.site_2#42")]
    [InlineData("https://github.com/acme/web/pull/42", "acme/web#42")]
    [InlineData("https://github.com/acme/web/pull/42/", "acme/web#42")]
    [InlineData("https://github.com/acme/web/pull/42/files?w=1#diff-1", "acme/web#42")]
    [InlineData("https://GitHub.com/acme/web/pull/42#issuecomment-7", "acme/web#42")]
    [InlineData("http://www.github.com/acme/web/pull/42", "acme/web#42")]
    [InlineData("github.com/acme/web/pull/42", "acme/web#42")]
    [InlineData("42", "acme/api#42")]
    [InlineData("#42", "acme/api#42")]
    public async Task A_pull_request_is_read_and_linked_as_the_cards_primary_one(string typed, string reference)
    {
        var hub = await Opened(Board("acme/api", Plain("crd_1")));
        hub.PrDraft = typed;

        await hub.LinkPr(Token);

        Assert.Equal(new LinkBoardCardBody("crd_1", "pr", reference, Primary: true), Assert.Single(_server.LinkedCards));
        Assert.Equal((string.Empty, string.Empty), (hub.PrDraft, hub.PrNote));
    }

    [Theory]
    [InlineData("the login one")]
    [InlineData("web#42")]
    [InlineData("acme/web")]
    [InlineData("acme/web#0")]
    [InlineData("acme/web#4x")]
    [InlineData("acme/web#99999999999")]
    [InlineData("#0")]
    [InlineData("-acme/web#42")]
    [InlineData("https://github.com/acme/web/issues/42")]
    [InlineData("https://github.com/acme/web/pull/42x")]
    [InlineData("https://github.com/acme/web/pulls")]
    [InlineData("https://github.com.example.org/acme/web/pull/42")]
    [InlineData("https://example.org/acme/web/pull/42")]
    public async Task Text_that_names_no_pull_request_says_so_stays_and_sends_nothing(string typed)
    {
        var hub = await Opened(Board("acme/api", Plain("crd_1")));
        hub.PrDraft = typed;

        await hub.LinkPr(Token);

        Assert.Empty(_server.LinkedCards);
        Assert.Equal((typed, Unread, true), (hub.PrDraft, hub.PrNote, hub.ShowLinkPr));
    }

    [Fact]
    public async Task A_number_on_a_board_with_no_repository_asks_for_the_whole_reference()
    {
        var hub = await Opened(Board(repo: null, Plain("crd_1")));
        hub.PrDraft = "#42";

        await hub.LinkPr(Token);

        Assert.Empty(_server.LinkedCards);
        Assert.Equal(("#42", NoRepo), (hub.PrDraft, hub.PrNote));
    }

    [Fact]
    public async Task A_refusal_shows_the_servers_sentence_keeps_the_text_and_goes_when_the_text_changes()
    {
        var hub = await Opened(Board("acme/api", Plain("crd_1")));
        _server.BoardWriteError = new Error("SND-CARD-001", ErrorKind.Conflict, "acme/api#42 is held by the card crd_9");
        hub.PrDraft = "#42";

        await hub.LinkPr(Token);
        Assert.Equal(("#42", "acme/api#42 is held by the card crd_9", true), (hub.PrDraft, hub.PrNote, hub.ShowLinkPr));

        hub.PrDraft = "#43";
        Assert.Equal(string.Empty, hub.PrNote);
    }

    [Fact]
    public async Task The_card_draws_the_pull_request_right_after_the_link_and_the_row_goes()
    {
        var hub = await Opened(Board("acme/api", Plain("crd_1")));
        Assert.True(hub.ShowLinkPr);
        _server.SeedBoards(Board("acme/api", Linked("crd_1", "acme/api#42")));   // what the server answers after the link
        hub.PrDraft = "42";

        await hub.LinkPr(Token);

        Assert.Equal(("acme/api#42", false), (hub.SelectedCard?.PrText, hub.ShowLinkPr));
    }

    [Fact]
    public async Task The_row_shows_on_a_stored_card_with_no_pull_request_only()
    {
        var withIssue = Plain("crd_2") with { Card = Plain("crd_2").Card with { IssueKey = "#7" } };
        var withOpenPr = BoardSamples.Card("crd_4", "To Do", "Open one", BoardSamples.Pr(43));
        var board = Board("acme/api", Plain("crd_1"), withIssue, Linked("crd_3", "acme/api#42"), withOpenPr) with { PrOnly = [BoardSamples.PrOnly(BoardSamples.Pr(44))] };
        var hub = await Opened(board);

        var shown = new List<string>();
        foreach (var card in hub.Columns.SelectMany(static c => c.Cards).ToList())
        {
            hub.SelectCard(card);
            if (hub.ShowLinkPr)
            {
                shown.Add(card.Id);
            }
        }

        Assert.Equal(["crd_1", "crd_2"], shown, StringComparer.Ordinal);
        hub.CloseDetail();
        Assert.False(hub.ShowLinkPr);
    }

    [Fact]
    public async Task A_link_made_elsewhere_takes_the_row_away_with_the_next_read()
    {
        var hub = await Opened(Board("acme/api", Plain("crd_1")));
        var changed = new List<string?>();
        hub.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        _server.SeedBoards(Board("acme/api", Linked("crd_1", "acme/api#42")));

        await hub.Refresh(_url, Token);

        Assert.False(hub.ShowLinkPr);
        Assert.Contains(nameof(hub.ShowLinkPr), changed, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_second_press_while_the_link_is_sent_sends_nothing_and_an_answer_for_a_card_that_was_left_writes_nothing()
    {
        var hub = await Opened(Board("acme/api", Plain("crd_1"), Plain("crd_2")));
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.HoldBoardCall("link crd_1", answer.Task);
        _server.BoardWriteError = new Error("SND-CARD-001", ErrorKind.Conflict, "held");
        hub.PrDraft = "42";

        var sent = hub.LinkPr(Token);
        await hub.LinkPr(Token);
        hub.SelectCard(hub.Columns.SelectMany(static c => c.Cards).Single(static c => string.Equals(c.Id, "crd_2", StringComparison.Ordinal)));
        hub.PrDraft = "43";
        answer.SetResult();
        await sent;

        _ = Assert.Single(_server.LinkedCards);
        Assert.Equal(("43", string.Empty), (hub.PrDraft, hub.PrNote));
    }

    private async Task<BoardHubViewModel> Opened(ComposedBoardView board)
    {
        _server.SeedBoards(board);
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        await hub.Refresh(_url, Token);
        hub.SelectCard(hub.Columns.SelectMany(static c => c.Cards).First());
        return hub;
    }

    private static ComposedBoardView Board(string? repo, params BoardCardView[] cards) =>
        new(new BoardRowView("brd_1", "Board", ["To Do", "In Review"], repo), cards, [], LeftBehind: 0, BoardSamples.Github);

    private static BoardCardView Plain(string id) => BoardSamples.Card(id, "To Do", "Login times out");

    private static BoardCardView Linked(string id, string pr) => Plain(id) with { Card = Plain(id).Card with { PrimaryPr = pr } };
}
