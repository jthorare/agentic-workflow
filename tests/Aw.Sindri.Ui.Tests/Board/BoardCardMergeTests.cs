using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Merge on a card asks first, and sends the head it asked about.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardMergeTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_press_on_a_pull_request_merged_already_says_already_merged()
    {
        _server.MergeAlready = true;
        using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        var card = await Card(hub);

        await hub.AskMerge(card, Token);
        await hub.Merge(card, Token);

        Assert.Equal("Already merged.", card.QuickActionStatusText);
    }

    [Fact]
    public async Task The_question_names_the_pull_request_the_head_and_the_review_and_the_press_sends_that_head()
    {
        using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        var card = await Card(hub);

        await hub.AskMerge(card, Token);
        Assert.Equal("Squash and merge acme/api#1 into main at 0123456? Approved. Checks passed.", card.MergeQuestion);
        Assert.Empty(_server.Merged);
        await hub.Merge(card, Token);
        await hub.Merge(card, Token);

        var sent = Assert.Single(_server.Merged);
        Assert.Equal(("acme/api#1", "main", "0123456789abcdef0123456789abcdef01234567"), (sent.Pull, sent.Base, sent.Head));
    }

    [Theory]
    [InlineData("merge", "Merge acme/api#1 into main")]
    [InlineData("rebase", "Rebase and merge acme/api#1 into main")]
    public async Task The_question_names_the_method_of_the_setting(string method, string start)
    {
        _server.MergeLook = new CardMergeView("acme/api#1", "0123456789abcdef0123456789abcdef01234567", "approved", Checks: "Passing", Base: "main") { Method = method };
        using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        var card = await Card(hub);

        await hub.AskMerge(card, Token);

        Assert.StartsWith(start, card.MergeQuestion, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("approved", "Approved", false)]
    [InlineData("none", "No review yet", true)]
    [InlineData("older", "No review of this head yet", true)]
    public async Task The_question_says_when_there_is_no_review_and_the_press_carries_it(string review, string said, bool unreviewed)
    {
        _server.MergeLook = new CardMergeView("acme/api#1", "0123456789abcdef0123456789abcdef01234567", review, Checks: "Passing", Base: "main");
        using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        var card = await Card(hub);

        await hub.AskMerge(card, Token);
        Assert.Equal($"Squash and merge acme/api#1 into main at 0123456? {said}. Checks passed.", card.MergeQuestion);
        await hub.Merge(card, Token);

        Assert.Equal(unreviewed, Assert.Single(_server.Merged).Unreviewed);
    }

    [Fact]
    public async Task A_pull_request_that_cannot_merge_says_why_and_takes_no_press()
    {
        _server.MergeLook = new CardMergeView("acme/api#1", "0123456789abcdef0123456789abcdef01234567", Blocker: "This pull request is a draft; nothing was merged");
        using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        var card = await Card(hub);

        await hub.AskMerge(card, Token);
        await hub.Merge(card, Token);

        Assert.Equal(("This pull request is a draft; nothing was merged", false), (card.MergeQuestion, card.CanConfirmMerge));
        Assert.Empty(_server.Merged);
    }

    [Fact]
    public async Task A_linked_pull_request_that_was_not_read_says_why_there_is_no_merge_button()
    {
        using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        var unread = BoardSamples.Card("crd_1", "In Progress", "Plan the route");
        _server.SeedBoards(BoardSamples.Board([unread with { Card = unread.Card with { PrimaryPr = "acme/api#1" } }], [], leftBehind: 0, BoardSamples.Github));
        await hub.Refresh(_url, Token);
        var card = hub.Columns.SelectMany(static c => c.Cards).Single();

        Assert.Equal(("Sindri hasn't read this pull request from GitHub yet.", false), (card.MergeUnreadNote, card.ShowMergeButton));
    }

    [Fact]
    public async Task A_pull_request_that_was_read_has_no_note_about_it()
    {
        using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());

        Assert.Empty((await Card(hub)).MergeUnreadNote);
    }

    [Fact]
    public async Task A_merged_pull_request_has_no_merge_button_while_the_board_still_calls_it_open()
    {
        using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        _server.MergeLook = new CardMergeView(BoardSamples.Pr(1).Pr, new string('a', 40), "approved", Checks: "Passing", Base: "main");
        var card = await Card(hub);
        await hub.AskMerge(card, Token);
        await hub.Merge(card, Token);
        var pr = BoardSamples.Pr(1);

        // why: a later read with the old record, changed enough that the card is drawn again
        _server.SeedBoards(BoardSamples.Board([BoardSamples.Card("crd_1", "In Progress", "Plan the route", pr with { UpdatedAt = pr.UpdatedAt.AddMinutes(1) })], [], leftBehind: 0, BoardSamples.Github));
        await hub.Refresh(_url, Token);

        Assert.Equal(("Merged acme/app#1.", false), (card.QuickActionStatusText, card.ShowMergeButton));
    }

    [Fact]
    public async Task A_merged_pull_request_that_left_the_open_list_is_not_called_unread()
    {
        using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        _server.MergeLook = new CardMergeView(BoardSamples.Pr(1).Pr, new string('a', 40), "approved", Checks: "Passing", Base: "main");
        var card = await Card(hub);
        await hub.AskMerge(card, Token);
        await hub.Merge(card, Token);
        var linked = BoardSamples.Card("crd_1", "In Progress", "Plan the route");

        _server.SeedBoards(BoardSamples.Board([linked with { Card = linked.Card with { PrimaryPr = BoardSamples.Pr(1).Pr } }], [], leftBehind: 0, BoardSamples.Github));
        await hub.Refresh(_url, Token);

        Assert.Empty(card.MergeUnreadNote);
    }

    [Fact]
    public async Task A_pull_request_that_changed_drops_the_old_question()
    {
        using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        var card = await Card(hub);
        await hub.AskMerge(card, Token);
        var pr = BoardSamples.Pr(1);

        _server.SeedBoards(BoardSamples.Board([BoardSamples.Card("crd_1", "In Progress", "Plan the route", pr with { UpdatedAt = pr.UpdatedAt.AddMinutes(1) })], [], leftBehind: 0, BoardSamples.Github));
        await hub.Refresh(_url, Token);

        Assert.False(card.IsAskingMerge);
    }

    [Fact]
    public async Task A_pull_request_without_a_card_has_no_merge_button()
    {
        using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        _server.SeedBoards(BoardSamples.Board([], [BoardSamples.PrOnly(BoardSamples.Pr(2))], leftBehind: 0, BoardSamples.Github));
        await hub.Refresh(_url, Token);

        Assert.False(hub.Columns.SelectMany(static c => c.Cards).Single().ShowMergeButton);
    }

    private async Task<BoardCardViewModel> Card(BoardHubViewModel hub)
    {
        _server.SeedBoards(BoardSamples.Board([BoardSamples.Card("crd_1", "In Progress", "Plan the route", BoardSamples.Pr(1))], [], leftBehind: 0, BoardSamples.Github));
        await hub.Refresh(_url, Token);
        return hub.Columns.SelectMany(static c => c.Cards).Single();
    }
}
