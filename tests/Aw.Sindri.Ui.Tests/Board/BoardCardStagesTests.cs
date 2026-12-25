using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Issue 6340: the steps under a card's title show only what is known, whatever column the card is in.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardStagesTests
{
    private static BoardCardPorts Ports => new((_, _) => Task.FromResult<Error?>(null), new FakeLauncher().OpenUri);

    // a stored card bound to PR #42; the server sends no live state for one that isn't open
    private static BoardCardView Linked(string column, BoardPrStatusView? pr = null, int sessions = 0)
    {
        var card = BoardSamples.Card("crd_1", column, "Shipped", pr, sessions: sessions, working: 0);
        return card with { Card = card.Card with { PrimaryPr = "acme/app#42" } };
    }

    private static BoardCardRunSummaryView Ended(string status) => new("stage-build@1:1", "stage-build", status, Error: null, BoardSamples.Noon);

    private static string Drawn(BoardCardViewModel card) => string.Join(" · ", card.Stages.Select(static s => s.Glyph + s.Label));

    [Theory]
    [InlineData(0, "●Todo · ○Agent · ○PR · ○Merged")]
    [InlineData(1, "●Todo · ●Agent · ○PR · ○Merged")]
    public void A_done_card_with_no_pull_request_reached_neither_PR_nor_Merged(int sessions, string drawn)
    {
        var card = new BoardCardViewModel(BoardSamples.Card("crd_1", "Done", "Local chore", sessions: sessions, working: 0), Ports);

        Assert.Equal(drawn, Drawn(card));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_done_card_with_an_open_pull_request_is_not_merged(bool draft)
    {
        var card = new BoardCardViewModel(Linked("Done", BoardSamples.Pr(42, draft: draft)), Ports);

        Assert.Equal("●Todo · ○Agent · ○PR · ○Merged", Drawn(card));
        Assert.Equal((!draft, false), (card.Stages[2].IsOpen, card.Stages[2].IsMerged));
        Assert.Equal((draft ? "Draft PR #42" : "PR #42 open", "Done", false), (card.StatusLine, card.DetailAgentStatus, card.IsStatusDone));
    }

    [Theory]
    [InlineData("Done")]
    [InlineData("In Review")]
    public void A_pull_request_with_no_known_state_is_linked_and_its_merge_not_known(string column)
    {
        var card = new BoardCardViewModel(Linked(column, sessions: 1), Ports);

        Assert.Equal("●Todo · ●Agent · ●PR · ?Merged", Drawn(card));
    }

    [Fact]
    public void An_open_pull_request_alone_is_no_sign_of_an_agent()
    {
        var card = new BoardCardViewModel(Linked("In Review", BoardSamples.Pr(42)), Ports);

        Assert.Equal("●Todo · ○Agent · ○PR · ○Merged", Drawn(card));
    }

    [Theory]
    [InlineData(0, "●Todo · ○Agent · ●PR · ●Merged")]
    [InlineData(1, "●Todo · ●Agent · ●PR · ●Merged")]
    public void A_merged_pull_request_reached_PR_and_Merged(int sessions, string drawn)
    {
        var card = new BoardCardViewModel(Linked("Done", sessions: sessions) with { PrMerged = true }, Ports);

        Assert.Equal(drawn, Drawn(card));
        Assert.Equal((true, true), (card.Stages[2].IsMerged, card.Stages[3].IsDone));
        Assert.Equal(("Merged · PR #42", "Merged", true), (card.StatusLine, card.DetailAgentStatus, card.IsStatusDone));
        Assert.DoesNotContain("doesn't know", card.Name, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Shipped")]
    [InlineData("Hands-off")]
    [InlineData("Needs you")]
    public void No_status_word_hides_that_the_pull_request_merged(string word)
    {
        var served = Linked("In Review") with { PrMerged = true, Status = new CardStatusView(word, "quiet", string.Empty, BoardSamples.Noon) };
        var card = new BoardCardViewModel(served with { Card = served.Card with { HandsOff = true } }, Ports);

        Assert.Equal(("●Todo · ○Agent · ●PR · ●Merged", "Merged · PR #42", false), (Drawn(card), card.StatusLine, card.HasPrStateNote));
    }

    [Fact]
    public void A_failed_run_does_not_hide_that_the_pull_request_merged()
    {
        var card = new BoardCardViewModel(Linked("In Review") with { PrMerged = true, LatestRun = Ended("failed") }, Ports);

        Assert.Equal(("●Merged", "Merged · PR #42"), (card.Stages[3].Glyph + card.Stages[3].Label, card.StatusLine));
    }

    [Fact]
    public void The_status_word_alone_is_no_proof_of_a_merge()
    {
        var card = new BoardCardViewModel(Linked("Done") with { Status = new CardStatusView("Merged", "ok", string.Empty, BoardSamples.Noon) }, Ports);

        Assert.Equal("●Todo · ○Agent · ●PR · ?Merged", Drawn(card));
    }

    [Theory]
    [InlineData("Done")]
    [InlineData("In Review")]
    public void A_pull_request_closed_without_a_merge_is_known_and_not_merged(string column)
    {
        var card = new BoardCardViewModel(Linked(column) with { PrMerged = false }, Ports);

        Assert.Equal(("●Todo · ○Agent · ●PR · ○Merged", "PR closed, not merged"), (Drawn(card), card.PrStateNote));
        Assert.False(card.IsStatusDone);
    }

    [Theory]
    [InlineData(false, "In Review", true)]
    [InlineData(false, "Done", false)]
    [InlineData(true, "In Review", false)]
    [InlineData(null, "In Review", false)]
    public void A_card_offers_start_again_only_after_its_pull_request_closed_without_a_merge(bool? merged, string column, bool start)
    {
        var card = new BoardCardViewModel(Linked(column) with { PrMerged = merged }, Ports);

        Assert.Equal(start, card.ShowStart);
    }

    [Theory]
    [InlineData("Done")]
    [InlineData("In Review")]
    public void The_cards_name_says_why_the_merge_has_no_answer(string column)
    {
        var card = new BoardCardViewModel(Linked(column), Ports);

        Assert.Contains("Sindri doesn't know if this pull request merged.", card.Name, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("In Progress", "succeeded")]
    [InlineData("Done", "succeeded")]
    [InlineData("Done", "failed")]
    public void The_agent_of_an_ended_run_keeps_its_step(string column, string status)
    {
        var card = new BoardCardViewModel(BoardSamples.Card("crd_1", column, "Shipped") with { HadAgent = true, LatestRun = Ended(status) }, Ports);

        Assert.Equal("●Todo · ●Agent · ○PR · ○Merged", Drawn(card));
    }

    [Fact]
    public void An_ended_run_that_started_no_agent_leaves_the_step_empty()
    {
        var card = new BoardCardViewModel(BoardSamples.Card("crd_1", "Done", "Shipped") with { LatestRun = Ended("succeeded") }, Ports);

        Assert.Equal("●Todo · ○Agent · ○PR · ○Merged", Drawn(card));
    }

    [Fact]
    public void Moving_a_card_to_Done_changes_none_of_its_later_steps()
    {
        var card = new BoardCardViewModel(Linked("In Review", BoardSamples.Pr(42, draft: true)), Ports);
        var before = Drawn(card);

        card.ApplyColumn("Done");

        Assert.Equal(before, Drawn(card));
    }
}
