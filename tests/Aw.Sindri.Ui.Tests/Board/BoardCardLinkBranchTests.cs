using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>A card with no linked branch is linked to one from its detail panel (issue 6830).</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardLinkBranchTests
{
    private const string Unread = "This is no branch: type owner/name:branch or paste its GitHub address.";
    private const string NoRepo = "This board names no repository: type owner/name:branch or paste its GitHub address.";

    // the server's own sentence (BoardCards.Links.cs)
    private const string Held = "branch:acme/api:work/link-branch is linked to the card crd_9, which is other work. Nothing was merged: the conflict is on the card crd_1 (sindri board card show crd_1).";

    private const string Changed = "acme/api:work/link-branch was not linked, because the card had changed. Check the card and link again.";

    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("acme/web:fix/login", "acme/web:fix/login")]
    [InlineData("  acme/web:fix/login ", "acme/web:fix/login")]
    [InlineData("acme/web.site_2:feat/v1.2-rc1", "acme/web.site_2:feat/v1.2-rc1")]
    [InlineData("https://github.com/acme/web/tree/fix/login", "acme/web:fix/login")]
    [InlineData("https://github.com/acme/web/tree/fix/login/", "acme/web:fix/login")]
    [InlineData("https://GitHub.com/acme/web/tree/work/link-branch?tab=1#readme", "acme/web:work/link-branch")]
    [InlineData("http://www.github.com/acme/web/tree/main", "acme/web:main")]
    [InlineData("github.com/acme/web/tree/fix/login", "acme/web:fix/login")]
    [InlineData("work/link-branch", "acme/api:work/link-branch")]
    [InlineData("  fix-login ", "acme/api:fix-login")]
    public async Task A_branch_is_read_and_linked_to_the_card(string typed, string reference)
    {
        var hub = await Opened(Board("acme/api", Plain("crd_1")));
        _server.CardReplies = WithBranch(reference);
        hub.BranchDraft = typed;

        await hub.LinkBranch(Token);

        Assert.Equal(new LinkBoardCardBody("crd_1", "branch", reference, Primary: false), Assert.Single(_server.LinkedCards));
        Assert.Equal((string.Empty, string.Empty, reference, true, false), (hub.BranchDraft, hub.BranchNote, hub.SelectedCard?.BranchText, hub.SelectedCard?.HasBranch, hub.ShowLinkBranch));
    }

    [Theory]
    [InlineData("the login one")]
    [InlineData("web:fix/login")]
    [InlineData("acme/web:")]
    [InlineData(":fix/login")]
    [InlineData("-acme/web:fix/login")]
    [InlineData("acme/web:fix..login")]
    [InlineData("acme/web:-bad")]
    [InlineData("acme/web:/bad")]
    [InlineData("acme/web:.bad")]
    [InlineData("acme/web:bad/")]
    [InlineData("acme/web:bad.")]
    [InlineData("acme/web:bad.lock")]
    [InlineData("acme/web:a//b")]
    [InlineData("acme/web:a/.b")]
    [InlineData("acme/web:a@{b}")]
    [InlineData("acme/web:a~1")]
    [InlineData("acme/web:refs/heads/main")]
    [InlineData("@")]
    [InlineData("refs/heads/fix/login")]
    [InlineData("https://github.com/acme/web/pull/42")]
    [InlineData("https://github.com/acme/web/issues/42")]
    [InlineData("https://github.com/acme/web/tree/")]
    [InlineData("https://github.com.example.org/acme/web/tree/fix/login")]
    [InlineData("https://example.org/acme/web/tree/fix/login")]
    [InlineData("github.com/acme/web/pull/42")]
    public async Task Text_that_names_no_branch_says_so_stays_and_sends_nothing(string typed)
    {
        var hub = await Opened(Board("acme/api", Plain("crd_1")));
        hub.BranchDraft = typed;

        await hub.LinkBranch(Token);

        Assert.Empty(_server.LinkedCards);
        Assert.Equal((typed, Unread, true, true), (hub.BranchDraft, hub.BranchNote, hub.IsBranchRefused, hub.ShowLinkBranch));
    }

    [Fact]
    public async Task A_bare_branch_on_a_board_with_no_repository_asks_for_the_whole_reference()
    {
        var hub = await Opened(Board(repo: null, Plain("crd_1")));
        hub.BranchDraft = "work/link-branch";

        await hub.LinkBranch(Token);

        Assert.Empty(_server.LinkedCards);
        Assert.Equal(("work/link-branch", NoRepo, true), (hub.BranchDraft, hub.BranchNote, hub.IsBranchRefused));
    }

    [Fact]
    public async Task A_refusal_shows_the_servers_sentence_keeps_the_text_and_goes_when_the_text_changes()
    {
        var hub = await Opened(Board("acme/api", Plain("crd_1")));
        _server.BoardWriteError = new Error("SND-CARD-001", ErrorKind.Conflict, Held);
        hub.BranchDraft = "work/link-branch";

        await hub.LinkBranch(Token);
        Assert.Equal(("work/link-branch", Held, true, true), (hub.BranchDraft, hub.BranchNote, hub.IsBranchRefused, hub.ShowLinkBranch));

        hub.BranchDraft = "work/other-branch";
        Assert.Equal(string.Empty, hub.BranchNote);
    }

    [Fact]
    public async Task The_row_shows_on_a_stored_card_with_no_linked_branch_only()
    {
        _server.ReadReplies = card => Task.FromResult<Result<CardReplyDetailView>>(
            string.Equals(card, "crd_linked", StringComparison.Ordinal) ? WithBranch("acme/api:work/existing") : FakeSindriApi.NoAgentRead);
        var board = Board("acme/api", Plain("crd_plain"), Plain("crd_linked")) with { PrOnly = [BoardSamples.PrOnly(BoardSamples.Pr(44))] };
        var hub = await Opened(board);

        var shown = new List<string>();
        foreach (var card in hub.Columns.SelectMany(static c => c.Cards).ToList())
        {
            hub.SelectCard(card);
            await hub.LoadReplies(Token);
            if (hub.ShowLinkBranch)
            {
                shown.Add(card.Id);
            }
        }

        Assert.Equal(["crd_plain"], shown, StringComparer.Ordinal);
        hub.CloseDetail();
        Assert.False(hub.ShowLinkBranch);
    }

    [Fact]
    public async Task A_link_made_elsewhere_takes_the_row_away_with_the_next_card_read()
    {
        var hub = await Opened(Board("acme/api", Plain("crd_1")));
        var changed = new List<string?>();
        hub.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        _server.CardReplies = WithBranch("acme/api:work/link-branch");

        await hub.LoadReplies(Token);

        Assert.Equal((false, "acme/api:work/link-branch"), (hub.ShowLinkBranch, hub.SelectedCard?.BranchText));
        Assert.Contains(nameof(hub.ShowLinkBranch), changed, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_second_press_while_the_link_is_sent_sends_nothing_and_an_answer_for_a_card_that_was_left_writes_nothing()
    {
        var hub = await Opened(Board("acme/api", Plain("crd_1"), Plain("crd_2")));
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.HoldBoardCall("link crd_1", answer.Task);
        _server.BoardWriteError = new Error("SND-CARD-001", ErrorKind.Conflict, "held");
        hub.BranchDraft = "work/one";

        var sent = hub.LinkBranch(Token);
        await hub.LinkBranch(Token);
        Open(hub, "crd_2");
        hub.BranchDraft = "work/two";
        answer.SetResult();
        await sent;

        _ = Assert.Single(_server.LinkedCards);
        Assert.Equal(("work/two", string.Empty), (hub.BranchDraft, hub.BranchNote));
    }

    [Fact]
    public async Task A_press_on_another_card_while_a_link_is_sent_sends_its_own_link()
    {
        var hub = await Opened(Board("acme/api", Plain("crd_1"), Plain("crd_2")));
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.HoldBoardCall("link crd_1", answer.Task);
        hub.BranchDraft = "work/one";

        var sent = hub.LinkBranch(Token);
        Open(hub, "crd_2");
        hub.BranchDraft = "work/two";
        await hub.LinkBranch(Token);
        answer.SetResult();
        await sent;

        Assert.Equal([("crd_1", "acme/api:work/one"), ("crd_2", "acme/api:work/two")], _server.LinkedCards.Select(static l => (l.Card, l.Reference)));
    }

    [Fact]
    public async Task A_link_whose_read_fails_says_that_it_was_made()
    {
        var hub = await Opened(Board("acme/api", Plain("crd_1")));
        _server.CardRepliesError = new Error("SND-UI-002", ErrorKind.Unavailable, "Sindri did not answer");
        hub.BranchDraft = "work/link-branch";

        await hub.LinkBranch(Token);

        Assert.Equal((string.Empty, "The branch is linked. The card shows it when the board is read again.", false, true), (hub.BranchDraft, hub.BranchNote, hub.IsBranchRefused, hub.ShowLinkBranch));
    }

    [Fact]
    public async Task The_link_carries_the_version_of_the_card_the_panel_shows()
    {
        var hub = await Opened(Board("acme/api", At(7, Plain("crd_1"))));
        hub.BranchDraft = "work/link-branch";

        await hub.LinkBranch(Token);

        Assert.Equal(7, Assert.Single(_server.LinkedCards).Version);
    }

    [Fact]
    public async Task A_card_that_changed_meanwhile_is_read_again_and_the_panel_says_so()
    {
        var hub = await Opened(Board("acme/api", At(7, Plain("crd_1"))));
        _server.BoardWriteError = new Error("SND-CARD-409", ErrorKind.Conflict, "the card moved on");
        _server.SeedBoards(Board("acme/api", At(8, Plain("crd_1"))));
        hub.BranchDraft = "work/link-branch";

        await hub.LinkBranch(Token);
        Assert.Equal(("work/link-branch", Changed, true), (hub.BranchDraft, hub.BranchNote, hub.IsBranchRefused));

        await hub.LinkBranch(Token);
        Assert.Equal([7, 8], _server.LinkedCards.Select(static l => l.Version ?? 0));
    }

    [Fact]
    public async Task Nothing_says_not_linked_when_the_card_already_shows_that_branch()
    {
        var hub = await Opened(Board("acme/api", At(7, Plain("crd_1"))));
        _server.BoardWriteError = new Error("SND-CARD-409", ErrorKind.Conflict, "the card moved on");
        _server.SeedBoards(Board("acme/api", At(8, Plain("crd_1"))));
        _server.CardReplies = WithBranch("acme/api:work/link-branch");
        hub.BranchDraft = "Acme/API:work/link-branch";

        await hub.LinkBranch(Token);

        Assert.Equal((false, string.Empty, string.Empty), (hub.ShowLinkBranch, hub.BranchNote, hub.SelectedCard?.NoteText));
    }

    [Fact]
    public async Task While_the_link_is_sent_the_row_is_off()
    {
        var hub = await Opened(Board("acme/api", Plain("crd_1"), Plain("crd_2")));
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.HoldBoardCall("link crd_1", answer.Task);
        hub.BranchDraft = "work/link-branch";

        var sent = hub.LinkBranch(Token);
        Assert.Equal((true, false), (hub.IsSendingBranch, hub.CanLinkBranch));
        Open(hub, "crd_2");
        Assert.False(hub.IsSendingBranch);
        Open(hub, "crd_1");
        Assert.True(hub.IsSendingBranch);
        answer.SetResult();
        await sent;

        Assert.False(hub.IsSendingBranch);
    }

    [Fact]
    public async Task A_refusal_for_a_card_that_was_left_is_told_on_that_card()
    {
        var hub = await Opened(Board("acme/api", Plain("crd_1"), Plain("crd_2")));
        var left = hub.SelectedCard;
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.HoldBoardCall("link crd_1", answer.Task);
        _server.BoardWriteError = new Error("SND-CARD-001", ErrorKind.Conflict, Held);
        hub.BranchDraft = "work/link-branch";

        var sent = hub.LinkBranch(Token);
        Open(hub, "crd_2");
        answer.SetResult();
        await sent;

        Assert.StartsWith("Couldn't link acme/api:work/link-branch.", left?.NoteText, StringComparison.Ordinal);
        Assert.Equal(string.Empty, hub.SelectedCard?.NoteText);
    }

    [Fact]
    public async Task The_row_stays_hidden_while_card_links_are_loading_or_failed_to_load()
    {
        var pending = new TaskCompletionSource<Result<CardReplyDetailView>>(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.ReadReplies = _ => pending.Task;
        _server.SeedBoards(Board("acme/api", Plain("crd_1")));
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        await hub.Refresh(_url, Token);

        hub.SelectCard(hub.Columns.SelectMany(static c => c.Cards).Single());
        Assert.False(hub.ShowLinkBranch);

        pending.SetResult(new Error("SND-UI-002", ErrorKind.Unavailable, "Sindri did not answer"));
        await hub.LoadReplies(Token);
        Assert.False(hub.ShowLinkBranch);

        _server.ReadReplies = null;
        _server.CardReplies = FakeSindriApi.NoAgentRead;
        await hub.LoadReplies(Token);
        Assert.True(hub.ShowLinkBranch);
    }

    [Fact]
    public async Task While_the_post_link_reload_is_in_flight_the_row_stays_locked_and_ignores_a_second_send()
    {
        var hub = await Opened(Board("acme/api", Plain("crd_1")));
        var reload = new TaskCompletionSource<Result<CardReplyDetailView>>(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.ReadReplies = _ => reload.Task;
        hub.BranchDraft = "work/one";

        var first = hub.LinkBranch(Token);
        Assert.Equal((true, false), (hub.IsSendingBranch, hub.CanLinkBranch));
        hub.BranchDraft = "work/two";
        Assert.False(hub.CanLinkBranch);
        await hub.LinkBranch(Token);
        _ = Assert.Single(_server.LinkedCards);

        reload.SetResult(WithBranch("acme/api:work/one"));
        await first;

        Assert.Equal((false, false, "acme/api:work/one"), (hub.IsSendingBranch, hub.ShowLinkBranch, hub.SelectedCard?.BranchText));
        _ = Assert.Single(_server.LinkedCards);
    }

    [Fact]
    public async Task A_409_after_switching_cards_reloads_the_original_cards_links_and_suppresses_a_false_error_when_already_linked()
    {
        var hub = await Opened(Board("acme/api", At(7, Plain("crd_1")), Plain("crd_2")));
        var left = hub.SelectedCard!;
        var linkGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.HoldBoardCall("link crd_1", linkGate.Task);
        _server.BoardWriteError = new Error("SND-CARD-409", ErrorKind.Conflict, "the card moved on");
        _server.SeedBoards(Board("acme/api", At(8, Plain("crd_1")), Plain("crd_2")));
        _server.ReadReplies = card => Task.FromResult<Result<CardReplyDetailView>>(
            string.Equals(card, "crd_1", StringComparison.Ordinal) ? WithBranch("acme/api:work/link-branch") : FakeSindriApi.NoAgentRead);
        hub.BranchDraft = "work/link-branch";

        var sent = hub.LinkBranch(Token);
        Open(hub, "crd_2");
        linkGate.SetResult();
        await sent;

        Assert.Equal((string.Empty, "acme/api:work/link-branch"), (left.NoteText, left.BranchText));
        Assert.Equal(string.Empty, hub.SelectedCard?.NoteText);
    }

    [Fact]
    public async Task A_worktree_branch_shows_when_no_branch_is_linked_and_a_linked_branch_takes_precedence()
    {
        var card = Plain("crd_1") with { Worktrees = ["wt-existing"] };
        var hub = await Opened(Board("acme/api", card));

        Assert.Equal(("wt-existing", true, true), (hub.SelectedCard?.BranchText, hub.SelectedCard?.HasBranch, hub.ShowLinkBranch));

        _server.CardReplies = WithBranch("acme/api:work/link-branch");
        await hub.LoadReplies(Token);

        Assert.Equal(("acme/api:work/link-branch", true, false), (hub.SelectedCard?.BranchText, hub.SelectedCard?.HasBranch, hub.ShowLinkBranch));
    }

    private static CardReplyDetailView WithBranch(string branch) =>
        FakeSindriApi.NoAgentRead with { Links = [new CardLinkView("branch", branch)] };

    private static BoardCardView At(long version, BoardCardView card) => card with { Card = card.Card with { Version = version } };

    private static void Open(BoardHubViewModel hub, string card) =>
        hub.SelectCard(hub.Columns.SelectMany(static c => c.Cards).Single(c => string.Equals(c.Id, card, StringComparison.Ordinal)));

    private async Task<BoardHubViewModel> Opened(ComposedBoardView board)
    {
        _server.SeedBoards(board);
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        await hub.Refresh(_url, Token);
        hub.SelectCard(hub.Columns.SelectMany(static c => c.Cards).First());
        await hub.LoadReplies(Token);
        return hub;
    }

    private static ComposedBoardView Board(string? repo, params BoardCardView[] cards) =>
        new(new BoardRowView("brd_1", "Board", ["To Do", "In Review"], repo), cards, [], LeftBehind: 0, BoardSamples.Github);

    private static BoardCardView Plain(string id) => BoardSamples.Card(id, "To Do", "Login times out");
}
