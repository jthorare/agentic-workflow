using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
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

    // the server's own sentence (BoardCards.Links.cs)
    private const string Held = "pr:acme/api#42 is linked to the card crd_9, which is other work. Nothing was merged: the conflict is on the card crd_1 (sindri board card show crd_1).";

    private const string Changed = "acme/api#42 was not linked, because the card had changed. Check the card and link again.";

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
        _server.SeedBoards(Board("acme/api", Linked("crd_1", reference)));   // what the server answers after the link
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
        _server.BoardWriteError = new Error("SND-CARD-001", ErrorKind.Conflict, Held);
        hub.PrDraft = "#42";

        await hub.LinkPr(Token);
        Assert.Equal(("#42", Held, true), (hub.PrDraft, hub.PrNote, hub.ShowLinkPr));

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
        Open(hub, "crd_2");
        hub.PrDraft = "43";
        answer.SetResult();
        await sent;

        _ = Assert.Single(_server.LinkedCards);
        Assert.Equal(("43", string.Empty), (hub.PrDraft, hub.PrNote));
    }

    [Fact]
    public async Task A_link_that_succeeds_for_a_card_that_was_left_keeps_what_is_typed_on_the_open_one()
    {
        var hub = await Opened(Board("acme/api", Plain("crd_1"), Plain("crd_2")));
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.HoldBoardCall("link crd_1", answer.Task);
        hub.PrDraft = "42";

        var sent = hub.LinkPr(Token);
        Open(hub, "crd_2");
        hub.PrDraft = "43";
        answer.SetResult();
        await sent;

        Assert.Equal(("43", string.Empty), (hub.PrDraft, hub.PrNote));
    }

    [Fact]
    public async Task A_press_on_another_card_while_a_link_is_sent_sends_its_own_link()
    {
        var hub = await Opened(Board("acme/api", Plain("crd_1"), Plain("crd_2")));
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.HoldBoardCall("link crd_1", answer.Task);
        hub.PrDraft = "42";

        var sent = hub.LinkPr(Token);
        Open(hub, "crd_2");
        hub.PrDraft = "43";
        await hub.LinkPr(Token);
        answer.SetResult();
        await sent;

        Assert.Equal([("crd_1", "acme/api#42"), ("crd_2", "acme/api#43")], _server.LinkedCards.Select(static l => (l.Card, l.Reference)));
    }

    [Fact]
    public async Task A_link_whose_read_fails_says_that_it_was_made()
    {
        var hub = await Opened(Board("acme/api", Plain("crd_1")));
        _server.BoardsError = new Error("SND-UI-002", ErrorKind.Unavailable, "Sindri did not answer");
        hub.PrDraft = "42";

        await hub.LinkPr(Token);

        Assert.Equal((string.Empty, "The pull request is linked. The card shows it when the board is read again.", true), (hub.PrDraft, hub.PrNote, hub.ShowLinkPr));
    }

    [Fact]
    public async Task The_note_of_a_link_is_gone_when_the_row_comes_back_later()
    {
        var hub = await Opened(Board("acme/api", Plain("crd_1")));
        _server.SeedBoards(Board("acme/api", Linked("crd_1", "acme/api#42")));
        hub.PrDraft = "42";
        await hub.LinkPr(Token);
        _server.SeedBoards(Board("acme/api", Plain("crd_1")));   // the link was removed on the command line

        await hub.Refresh(_url, Token);

        Assert.Equal((string.Empty, true), (hub.PrNote, hub.ShowLinkPr));
    }

    [Fact]
    public async Task The_link_carries_the_version_of_the_card_the_panel_shows()
    {
        var hub = await Opened(Board("acme/api", At(7, Plain("crd_1"))));
        hub.PrDraft = "42";

        await hub.LinkPr(Token);

        Assert.Equal(7, Assert.Single(_server.LinkedCards).Version);
    }

    [Fact]
    public async Task A_card_that_changed_meanwhile_is_read_again_and_the_panel_says_so()
    {
        var hub = await Opened(Board("acme/api", At(7, Plain("crd_1"))));
        _server.BoardWriteError = new Error("SND-CARD-409", ErrorKind.Conflict, "the card moved on");
        _server.SeedBoards(Board("acme/api", At(8, Plain("crd_1"))));
        hub.PrDraft = "42";

        await hub.LinkPr(Token);
        Assert.Equal(("42", Changed, true), (hub.PrDraft, hub.PrNote, hub.IsPrRefused));

        await hub.LinkPr(Token);
        Assert.Equal([7, 8], _server.LinkedCards.Select(static l => l.Version ?? 0));
    }

    [Fact]
    public async Task When_the_newer_card_has_a_pull_request_the_card_says_that_yours_was_not_linked()
    {
        var hub = await Opened(Board("acme/api", At(7, Plain("crd_1"))));
        _server.BoardWriteError = new Error("SND-CARD-409", ErrorKind.Conflict, "the card moved on");
        _server.SeedBoards(Board("acme/api", At(8, Linked("crd_1", "acme/api#41"))));   // somebody else linked #41
        hub.PrDraft = "42";

        await hub.LinkPr(Token);

        Assert.Equal((false, Changed), (hub.ShowLinkPr, hub.SelectedCard?.NoteText));
    }

    [Fact]
    public async Task While_the_link_is_sent_the_row_is_off()
    {
        var hub = await Opened(Board("acme/api", Plain("crd_1"), Plain("crd_2")));
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.HoldBoardCall("link crd_1", answer.Task);
        hub.PrDraft = "42";

        var sent = hub.LinkPr(Token);
        Assert.Equal((true, false), (hub.IsSendingPr, hub.CanLinkPr));
        Open(hub, "crd_2");
        Assert.False(hub.IsSendingPr);   // the other card's row is free
        Open(hub, "crd_1");
        Assert.True(hub.IsSendingPr);
        answer.SetResult();
        await sent;

        Assert.False(hub.IsSendingPr);
    }

    [Fact]
    public async Task A_refusal_for_a_card_that_was_left_is_told_on_that_card()
    {
        var hub = await Opened(Board("acme/api", Plain("crd_1"), Plain("crd_2")));
        var left = hub.SelectedCard;
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.HoldBoardCall("link crd_1", answer.Task);
        _server.BoardWriteError = new Error("SND-CARD-001", ErrorKind.Conflict, Held);
        hub.PrDraft = "42";

        var sent = hub.LinkPr(Token);
        Open(hub, "crd_2");
        answer.SetResult();
        await sent;

        Assert.StartsWith("Couldn't link acme/api#42.", left?.NoteText, StringComparison.Ordinal);
        Assert.Equal(string.Empty, hub.SelectedCard?.NoteText);
    }

    [Theory]
    [InlineData("acme/api#41", Changed)]
    [InlineData("acme/api#42", "")]
    public async Task A_refusal_whose_row_a_later_read_takes_away_moves_to_the_card_unless_the_card_shows_that_pull_request(string drawn, string told)
    {
        var hub = await Opened(Board("acme/api", At(7, Plain("crd_1"))));
        _server.BoardWriteError = new Error("SND-CARD-409", ErrorKind.Conflict, "the card moved on");
        _server.SeedBoards(Board("acme/api", At(8, Linked("crd_1", drawn))));
        var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var second = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.HoldBoardCall("list", first.Task);
        hub.PrDraft = "42";

        var sent = hub.LinkPr(Token);
        _server.HoldBoardCall("list", second.Task);
        var newer = hub.Refresh(_url, Token);
        first.SetResult();   // the read after the refusal shows nothing: a newer one was asked for
        await sent;
        Assert.Equal((true, Changed), (hub.ShowLinkPr, hub.PrNote));
        second.SetResult();
        await newer;

        Assert.Equal((false, told), (hub.ShowLinkPr, hub.SelectedCard?.NoteText));
    }

    [Fact]
    public async Task Nothing_says_not_linked_when_the_card_shows_that_pull_request()
    {
        var hub = await Opened(Board("acme/api", At(7, Plain("crd_1"))));
        _server.BoardWriteError = new Error("SND-CARD-409", ErrorKind.Conflict, "the card moved on");
        _server.SeedBoards(Board("acme/api", At(8, Linked("crd_1", "acme/api#42"))));   // Sindri stores the name in lower case
        hub.PrDraft = "Acme/API#42";

        await hub.LinkPr(Token);

        Assert.Equal((false, string.Empty, string.Empty), (hub.ShowLinkPr, hub.PrNote, hub.SelectedCard?.NoteText));
    }

    [Fact]
    public async Task An_error_for_a_row_that_a_read_took_away_is_told_on_the_card()
    {
        var hub = await Opened(Board("acme/api", Plain("crd_1")));
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.HoldBoardCall("link crd_1", answer.Task);
        _server.BoardWriteError = new Error("SND-UI-002", ErrorKind.Unavailable, "Sindri did not answer");
        hub.PrDraft = "42";

        var sent = hub.LinkPr(Token);
        _server.SeedBoards(Board("acme/api", Linked("crd_1", "acme/api#41")));
        await hub.Refresh(_url, Token);
        answer.SetResult();
        await sent;

        Assert.StartsWith("Couldn't link acme/api#42.", hub.SelectedCard?.NoteText, StringComparison.Ordinal);
        Assert.Equal(string.Empty, hub.PrNote);
    }

    private static BoardCardView At(long version, BoardCardView card) => card with { Card = card.Card with { Version = version } };

    private static void Open(BoardHubViewModel hub, string card) =>
        hub.SelectCard(hub.Columns.SelectMany(static c => c.Cards).Single(c => string.Equals(c.Id, card, StringComparison.Ordinal)));

    [Fact]
    public async Task A_card_with_no_pull_request_says_why_while_sindri_reads_none_of_its_repo()
    {
        const string Line = "workflow.forge.hosts does not list the host of api (forge.test), so Sindri does not look for pull requests from branches there.";
        var hub = await Opened(Board("acme/api", Plain("crd_1")) with { PullsSkipped = Line });

        Assert.Equal((Line, true, true), (hub.PullsSkipped, hub.HasPullsSkipped, hub.ShowLinkPr));

        _server.SeedBoards(Board("acme/api", Plain("crd_1")));   // the host was added
        await hub.Refresh(_url, Token);

        Assert.False(hub.HasPullsSkipped);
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
