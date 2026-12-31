using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>
/// What a re-read does to the board on the page: only what changed is redrawn, the answer asked for last is the one shown, the radar filter never stays on without its pill,
/// and the picked board stays picked while it exists.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class BoardHubRefreshTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private static readonly ComposedBoardView _billing =
        BoardSamples.Board([BoardSamples.Card("crd_9", "To Do", "Send the invoices")], [], leftBehind: 0, BoardSamples.Github) with { Board = new BoardRowView("brd_2", "Billing", ["To Do", "Done"], "acme/billing") };

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<BoardHubViewModel> Shown(params ComposedBoardView[] boards)
    {
        _server.SeedBoards(boards);
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        await hub.Refresh(_url, Token);
        return hub;
    }

    // The typical board with its first stored card (crd_1) served another way; every other card is as it was.
    private static ComposedBoardView WithFirstCard(BoardCardView card) => BoardSamples.Typical with { Cards = [card, BoardSamples.Typical.Cards![1]] };

    private static BoardCardView FirstCard(string column = "In Progress", string ci = "fail") =>
        BoardSamples.Card("crd_1", column, "Rate limit the export", BoardSamples.Pr(40, "Rate limit the export", ci: ci), sessions: 1);

    [Fact]
    public async Task A_change_on_one_card_leaves_the_other_cards_their_notes_and_the_columns_alone()
    {
        var hub = await Shown(BoardSamples.Typical);
        var review = hub.Columns[2];
        var other = review.Cards.Single(c => c.CanOpenInRex);
        _server.FocusRexError = new Error("SND-BOARD-005", ErrorKind.Unavailable, "Rex did not answer");
        await other.OpenInRex(Token);

        _server.SeedBoards(WithFirstCard(FirstCard()));
        await hub.Refresh(_url, Token);

        Assert.Same(review, hub.Columns[2]);
        Assert.Same(other, review.Cards.Single(c => c.CanOpenInRex));
        Assert.True(other.HasNote);
    }

    [Fact]
    public async Task A_changed_card_is_updated_in_place()
    {
        var hub = await Shown(BoardSamples.Typical);
        var card = hub.Columns[1].Cards.Single();
        var raised = new List<string?>();
        card.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        _server.SeedBoards(WithFirstCard(FirstCard()));
        await hub.Refresh(_url, Token);

        Assert.Same(card, hub.Columns[1].Cards.Single());
        Assert.Equal((true, false), (card.IsFailed, card.IsActive));
        Assert.Contains(card.Chips, c => string.Equals(c.Text, "CI failing", StringComparison.Ordinal));
        Assert.Contains(nameof(BoardCardViewModel.Chips), raised, StringComparer.Ordinal);
        Assert.Contains(nameof(BoardCardViewModel.IsFailed), raised, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_session_that_goes_idle_stops_reading_as_working_with_no_event()
    {
        var clock = new FakeTimeProvider(BoardSamples.Noon);
        _server.SeedBoards(WithFirstCard(BoardSamples.Card("crd_1", "In Progress", "Rate limit the export", sessions: 1, working: 1)));
        using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), clock: clock);
        await hub.Refresh(_url, Token);
        hub.SetShown(shown: true);
        await hub.CatchUp;
        var card = hub.Columns[1].Cards.Single();
        Assert.True(card.IsActive);
        var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        card.PropertyChanged += (_, _) =>
        {
            if (!card.IsActive)
            {
                _ = idle.TrySetResult();
            }
        };

        _server.SeedBoards(WithFirstCard(BoardSamples.Card("crd_1", "In Progress", "Rate limit the export", sessions: 1, working: 0)));
        clock.Advance(BoardHubViewModel.SessionReadEvery);

        await idle.Task.WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, Token);   // real time: the fake clock never runs out on its own
        Assert.False(card.IsActive);
    }

    [Fact]
    public async Task A_card_that_moves_is_the_same_card_in_its_new_column()
    {
        var hub = await Shown(BoardSamples.Typical);
        var card = hub.Columns[1].Cards.Single();

        _server.SeedBoards(WithFirstCard(FirstCard(column: "Done")));
        await hub.Refresh(_url, Token);

        Assert.Empty(hub.Columns[1].Cards);
        Assert.Same(card, hub.Columns[3].Cards.Single());
    }

    [Fact]
    public async Task A_refused_Open_in_Rex_that_ends_after_a_refresh_still_shows_on_the_card()
    {
        var hub = await Shown(BoardSamples.Typical);
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.FocusRexError = new Error("SND-BOARD-005", ErrorKind.Unavailable, "Rex did not answer");
        _server.HoldBoardCall("focus blk_42", answer.Task);
        var opening = hub.Columns[2].Cards.Single(c => c.CanOpenInRex).OpenInRex(Token);

        _server.SeedBoards(WithFirstCard(FirstCard()));
        await hub.Refresh(_url, Token);
        answer.SetResult();
        await opening;

        Assert.True(hub.Columns[2].Cards.Single(c => c.CanOpenInRex).HasNote);
    }

    [Fact]
    public async Task The_radar_filter_goes_off_when_the_call_to_action_takes_the_pills_place()
    {
        var hub = await Shown(BoardSamples.Typical);
        hub.ToggleRadar();

        _server.SeedBoards(BoardSamples.Typical with { Github = new BoardSourceView("github", Usable: false, BoardSamples.Noon, "SND-INDEX-401") });
        await hub.Refresh(_url, Token);

        Assert.Equal((true, false, 9, false), (hub.ShowsConnect, hub.IsRadarOn, hub.VisibleCards, hub.ShowsRadarEmpty));
    }

    [Fact]
    public async Task With_two_boards_the_other_one_can_be_picked()
    {
        var hub = await Shown(BoardSamples.Typical, _billing);

        Assert.True(hub.ShowsPicker);
        await hub.Pick("brd_2", Token);

        Assert.Equal(("Billing", 1), (hub.BoardName, hub.VisibleCards));
        Assert.Equal(["To Do", "Done"], hub.Columns.Select(c => c.Name), StringComparer.Ordinal);
    }

    [Fact]
    public async Task The_picked_board_stays_across_a_refresh_and_the_first_one_shows_when_it_is_gone()
    {
        var hub = await Shown(BoardSamples.Typical, _billing);
        await hub.Pick("brd_2", Token);

        await hub.Refresh(_url, Token);
        var refreshed = hub.BoardName;
        _server.SeedBoards(BoardSamples.Typical);
        await hub.Refresh(_url, Token);

        Assert.Equal(("Billing", "Engineering", false), (refreshed, hub.BoardName, hub.ShowsPicker));
    }

    [Fact]
    public async Task A_picked_board_that_cant_be_read_is_a_failed_page_not_the_other_boards_cards()
    {
        var hub = await Shown(BoardSamples.Typical, _billing);

        _server.BoardsError = new Error("SND-UI-002", ErrorKind.Unavailable, "no answer");
        await hub.Pick("brd_2", Token);
        var failed = (hub.IsFailed, hub.HasBoard, hub.Columns.Count);
        _server.BoardsError = null;
        await hub.Retry(Token);

        Assert.Equal((true, false, 0), failed);
        Assert.Equal((false, "Billing"), (hub.IsFailed, hub.BoardName));
    }

    [Fact]
    public async Task A_slow_older_answer_never_replaces_a_newer_one()
    {
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hub = await Shown(BoardSamples.Typical);
        _server.SeedBoards(BoardSamples.Board([], [BoardSamples.PrOnly(BoardSamples.Pr(47, "Older"))], leftBehind: 0, BoardSamples.Github));
        _server.HoldBoardCall("get brd_1", answer.Task);
        var older = hub.Refresh(_url, Token);

        _server.SeedBoards(BoardSamples.Board([], [BoardSamples.PrOnly(BoardSamples.Pr(47, "Newer"))], leftBehind: 0, BoardSamples.Github));
        await hub.Refresh(_url, Token);
        answer.SetResult();
        await older;

        Assert.Equal("Newer", hub.Columns.SelectMany(c => c.Cards).Single().Title);
    }

    [Fact]
    public async Task A_slow_older_failure_never_marks_a_newer_board_stale()
    {
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.SeedBoards(BoardSamples.Typical);
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        _server.BoardsError = new Error("SND-UI-002", ErrorKind.Unavailable, "no answer");
        _server.HoldBoardCall("list", answer.Task);
        var older = hub.Refresh(_url, Token);

        _server.BoardsError = null;
        await hub.Refresh(_url, Token);
        answer.SetResult();
        await older;

        Assert.Equal((true, false, string.Empty), (hub.HasBoard, hub.IsStale, hub.FailedText));
    }

    [Fact]
    public async Task Picking_unloaded_board_selects_and_shows_reading_immediately_and_revisiting_shows_cached_board_before_fetch()
    {
        var hub = await Shown(BoardSamples.Typical, _billing);

        // Unloaded board: selection updates and loading state shows immediately while GetBoard is held.
        var holdBilling = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.HoldBoardCall("get brd_2", holdBilling.Task);
        var pickBilling = hub.Pick("brd_2", Token);

        Assert.Equal(("brd_2", true, true, false), (hub.SelectedBoard?.Id, hub.SelectedBoard?.IsSelected, hub.IsReading, hub.HasBoard));
        holdBilling.SetResult();
        await pickBilling;
        Assert.Equal(("Billing", false, true), (hub.BoardName, hub.IsReading, hub.HasBoard));

        // Revisiting Engineering: cached board renders synchronously before GetBoard completes, then updates on revalidate.
        var holdEng = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.HoldBoardCall("get brd_1", holdEng.Task);
        var pickEng = hub.Pick("brd_1", Token);

        Assert.Equal(("Engineering", false, true, true), (hub.BoardName, hub.IsReading, hub.HasBoard, hub.SelectedBoard?.IsSelected));
        holdEng.SetResult();
        await pickEng;
        Assert.Equal("Engineering", hub.BoardName);
    }
}
