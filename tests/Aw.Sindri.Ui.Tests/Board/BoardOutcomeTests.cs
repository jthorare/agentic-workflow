using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>A board shows what its cards proved, and a click opens the card at its proof.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardOutcomeTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");
    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<BoardHubViewModel> Shown(ComposedBoardView board, Result<BoardOutcomesView>? outcomes = null, ComposedBoardView? other = null)
    {
        _server.SeedBoards(other is null ? [board] : [board, other]);
        if (outcomes is not null)
        {
            _server.BoardOutcomes["brd_1"] = outcomes;
        }

        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        await hub.Refresh(_url, Token);
        return hub;
    }

    private static BoardCardViewModel Card(BoardHubViewModel hub, string id) => hub.Columns.SelectMany(static c => c.All).Single(c => string.Equals(c.Id, id, StringComparison.Ordinal));

    private static ComposedBoardView WithFinished(ComposedBoardView board, params string[] cards) => board with
    {
        Finished = [.. cards.Select(static c => new BoardCardRowView(c, "Done", "Card " + c, Version: 1, UpdatedAt: BoardSamples.Noon))],
        FinishedCount = cards.Length,
    };

    [Fact]
    public async Task A_finished_board_lists_every_verified_outcome_and_the_line_shows_three()
    {
        string[] ids = ["crd_1", "crd_2", "crd_3", "crd_4", "crd_5"];

        var hub = await Shown(BoardOutcomeSamples.Done(ids), BoardOutcomeSamples.Board([.. ids.Select(static id => BoardOutcomeSamples.Proven(id))]));

        Assert.True(hub.ShowsVerifiedOutcomes);
        Assert.Equal(("5/5 proven", 5, 3, "+2 more"), (hub.OutcomesRatioText, hub.VerifiedOutcomes.Count, hub.OutcomeChips.Count, hub.MoreOutcomesText));
        Assert.Equal(("Page weight 65.8 KB → 9.4 KB", "-86%"), (hub.OutcomeChips[0].Text, hub.OutcomeChips[0].Delta));
    }

    [Fact]
    public async Task A_board_is_finished_only_with_cards_and_only_when_all_are_done()
    {
        Assert.False((await Shown(BoardOutcomeSamples.Done())).IsBoardFinished);
        Assert.False((await Shown(BoardSamples.Typical)).IsBoardFinished);
        Assert.True((await Shown(WithFinished(BoardOutcomeSamples.Done(), "crd_f1"))).IsBoardFinished);
    }

    [Fact]
    public async Task A_failed_read_says_so_leaves_the_board_and_a_retry_clears_it()
    {
        var hub = await Shown(BoardOutcomeSamples.Done("crd_1"), new Error("SND-UI-002", ErrorKind.Unavailable, "gone"));
        Assert.Equal((true, true, false), (hub.HasOutcomesError, hub.HasBoard, hub.ShowsOutcomes));

        _server.BoardOutcomes["brd_1"] = BoardOutcomeSamples.Board(BoardOutcomeSamples.Proven("crd_1"));
        await hub.LoadOutcomes(Token);

        Assert.Equal((false, true), (hub.HasOutcomesError, hub.ShowsOutcomes));
    }

    [Fact]
    public async Task The_first_read_says_it_is_reading()
    {
        var answered = new TaskCompletionSource();
        _server.HoldBoardCall("outcomes brd_1", answered.Task);
        var hub = await Shown(BoardOutcomeSamples.Done("crd_1"), BoardOutcomeSamples.Board(BoardOutcomeSamples.Proven("crd_1")));
        Assert.True(hub.IsReadingOutcomes);

        answered.SetResult();
        await hub.LoadOutcomes(Token);

        Assert.False(hub.IsReadingOutcomes);
    }

    [Fact]
    public async Task A_late_answer_of_the_last_board_never_shows_on_the_next_one()
    {
        var late = new TaskCompletionSource();
        _server.HoldBoardCall("outcomes brd_1", late.Task);
        var first = BoardOutcomeSamples.Done("crd_1");
        var hub = await Shown(first, BoardOutcomeSamples.Board(BoardOutcomeSamples.Proven("crd_1")), BoardOutcomeSamples.Done("crd_2") with { Board = first.Board with { Id = "brd_2", Name = "Other" } });

        await hub.Pick("brd_2", Token);
        late.SetResult();
        await Task.Yield();
        await hub.LoadOutcomes(Token);

        Assert.Empty(hub.VerifiedOutcomes);
    }

    [Theory]
    [InlineData("stale", "still-there", true, "Proof failed", "error")]
    [InlineData("stale", "fixed", true, "Stale (HEAD moved)", "attention")]
    [InlineData("subjectivePending", "fixed", true, "Sign-off needed", "attention")]
    [InlineData("proven", "fixed", true, "Proven", "ok")]
    [InlineData("exempt", null, true, "Exempt", "draft")]
    [InlineData("unproven", null, true, "Unproven", "attention")]
    [InlineData("unproven", null, false, "Legacy (pre-gate)", "draft")]
    public void The_first_badge_that_holds_wins(string status, string? verdict, bool gated, string text, string tone)
    {
        var badge = BoardProofBadge.Of(BoardOutcomeSamples.Of("crd_1", status, verdict), gated);

        Assert.Equal((text, tone), (badge.Text, badge.Tone));
    }

    [Fact]
    public async Task Only_done_cards_have_a_badge_and_a_finished_row_is_drawn_again_when_its_proof_changes()
    {
        var board = WithFinished(BoardSamples.Board([BoardSamples.Card("crd_1", "Done", "A"), BoardSamples.Card("crd_2", "Backlog", "B")], [], leftBehind: 0, BoardSamples.Github), "crd_f1", "crd_f2");
        var hub = await Shown(board, BoardOutcomeSamples.Board(BoardOutcomeSamples.Proven("crd_1"), BoardOutcomeSamples.Of("crd_f1", "unproven", verdict: null)));
        Assert.Equal(("Proven", null), (Card(hub, "crd_1").ProofBadge?.Text, Card(hub, "crd_2").ProofBadge));
        var (changed, same) = (hub.Finished.Rows[0], hub.Finished.Rows[1]);
        Assert.Equal("Unproven", changed.Badge?.Text);

        _server.BoardOutcomes["brd_1"] = BoardOutcomeSamples.Board(BoardOutcomeSamples.Proven("crd_f1", finished: true));
        await hub.LoadOutcomes(Token);

        Assert.False(changed.ReadsAs(hub.Finished.Rows[0]));
        Assert.Equal("Proven", hub.Finished.Rows[0].Badge?.Text);
        Assert.Same(same, hub.Finished.Rows[1]);
    }

    [Fact]
    public async Task An_outcome_of_a_folded_card_opens_it_read_only_at_its_details()
    {
        string[] finished = ["crd_f1", "crd_f2", "crd_f3"];
        _server.StoredCards["crd_f3"] = new BoardCardRowView("crd_f3", "Done", "Card crd_f3", "ENG-9", Notes: "kept notes", Version: 4);
        _server.CardProof = BoardOutcomeSamples.Pack(BoardOutcomeSamples.Smaller);
        var hub = await Shown(WithFinished(BoardOutcomeSamples.Done(), finished), BoardOutcomeSamples.Board([.. finished.Select(static id => BoardOutcomeSamples.Proven(id, finished: true))]));
        Assert.DoesNotContain(hub.Finished.Rows, static r => string.Equals(r.Id, "crd_f3", StringComparison.Ordinal));

        await hub.FocusOutcomeCard("crd_f3", Token);

        var open = Assert.IsType<BoardCardViewModel>(hub.SelectedCard);
        Assert.Equal(("crd_f3", "kept notes", "ENG-9", true), (open.Id, open.Notes, open.IssueKey, hub.ShowDetailProperties));
        Assert.Equal((false, false, false), (open.CanEdit, open.IsDraggable, hub.HasDetailChat));
        Assert.Equal("The page is smaller", open.Proof.PrimaryHeadline);

        open.Notes = "typed";
        await hub.SaveDetails(open, Token);
        Assert.DoesNotContain(_server.BoardCallLog, static c => c.StartsWith("details", StringComparison.Ordinal));
        await hub.Refresh(_url, Token);
        Assert.Same(open, hub.SelectedCard);
    }

    [Fact]
    public async Task A_finished_card_that_is_back_on_the_board_can_be_edited_again()
    {
        _server.StoredCards["crd_f1"] = new BoardCardRowView("crd_f1", "Done", "Card crd_f1");
        var hub = await Shown(WithFinished(BoardOutcomeSamples.Done(), "crd_f1"), BoardOutcomeSamples.Board(BoardOutcomeSamples.Proven("crd_f1", finished: true)));
        await hub.FocusOutcomeCard("crd_f1", Token);

        _server.SeedBoards(BoardOutcomeSamples.Done("crd_f1"));
        await hub.Refresh(_url, Token);

        Assert.Same(Card(hub, "crd_f1"), hub.SelectedCard);
        Assert.True(hub.SelectedCard!.CanEdit);
    }

    [Fact]
    public async Task An_outcome_of_a_card_on_the_board_leaves_the_terminal_and_clears_the_filter_that_hides_it()
    {
        var hub = await Shown(BoardOutcomeSamples.Done("crd_1", "crd_2"), BoardOutcomeSamples.Board(BoardOutcomeSamples.Proven("crd_1")));
        hub.SelectCard(Card(hub, "crd_1"));
        Assert.True(hub.ShowDetailChat);
        hub.FilterQuery = "crd_2";

        await hub.FocusOutcomeCard("crd_1", Token);

        Assert.Equal((true, string.Empty, "The filter was cleared to show this card"), (hub.ShowDetailProperties, hub.FilterQuery, hub.OutcomeNotice));
        Assert.True(hub.HandleEscape());
        Assert.Equal((null, string.Empty), (hub.SelectedCard, hub.OutcomeNotice));
    }

    [Fact]
    public async Task An_outcome_keeps_its_numbers_when_its_file_is_gone()
    {
        _server.CardProof = BoardOutcomeSamples.Pack(BoardOutcomeSamples.Smaller, BoardOutcomeSamples.Smaller with { EvidenceRef = "shots/after.png", Kind = "subjective", Improved = false });
        var hub = await Shown(BoardOutcomeSamples.Done("crd_1"), BoardOutcomeSamples.Board(BoardOutcomeSamples.Proven("crd_1")));

        await hub.FocusOutcomeCard("crd_1", Token);

        var rows = hub.SelectedCard!.Proof.Outcomes;
        Assert.Equal(("Proven", 2), (hub.SelectedCard.Proof.Title, rows.Count));
        Assert.Equal((true, false, "Objective"), (rows[0].CanOpen, rows[0].IsPruned, rows[0].KindText));
        Assert.Equal((false, true, "65.8 KB → 9.4 KB", "Subjective"), (rows[1].CanOpen, rows[1].IsPruned, rows[1].Values, rows[1].KindText));
    }

    [Fact]
    public async Task A_pack_that_a_person_must_still_look_at_is_not_drawn_green()
    {
        var pack = BoardOutcomeSamples.Pack(BoardOutcomeSamples.Smaller);
        _server.CardProof = pack with { Proof = pack.Proof! with { PendingSubjectiveKind = "subjective" } };
        var hub = await Shown(BoardOutcomeSamples.Done("crd_1"), BoardOutcomeSamples.Board(BoardOutcomeSamples.Of("crd_1", "subjectivePending", "fixed")));

        await hub.FocusOutcomeCard("crd_1", Token);

        Assert.Equal(("Sign-off needed", false), (hub.SelectedCard!.Proof.Title, hub.SelectedCard.Proof.IsFixed));
    }

    [Fact]
    public async Task A_proof_that_cannot_be_read_offers_a_retry()
    {
        _server.CardProof = new Error("SND-PROOF-005", ErrorKind.Unavailable, "The store is locked");
        var hub = await Shown(BoardOutcomeSamples.Done("crd_1"), BoardOutcomeSamples.Board(BoardOutcomeSamples.Proven("crd_1")));
        await hub.FocusOutcomeCard("crd_1", Token);
        Assert.Equal((true, true), (hub.SelectedCard!.Proof.HasLoadError, hub.SelectedCard.Proof.IsShown));

        _server.CardProof = BoardOutcomeSamples.Pack(BoardOutcomeSamples.Smaller);
        await hub.LoadProof(Token);

        Assert.Equal((false, true), (hub.SelectedCard.Proof.HasLoadError, hub.SelectedCard.Proof.HasOutcomes));
    }
}
