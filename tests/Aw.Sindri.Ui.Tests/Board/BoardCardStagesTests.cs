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
    private static readonly CardStatusView _merged = new("Merged", "ok", string.Empty, BoardSamples.Noon);

    private static BoardCardPorts Ports => new((_, _) => Task.FromResult<Error?>(null), new FakeLauncher().OpenUri);

    // a stored card bound to PR #42; the server sends no live state for one that isn't open
    private static BoardCardView Linked(string column, BoardPrStatusView? pr = null, int sessions = 0)
    {
        var card = BoardSamples.Card("crd_1", column, "Shipped", pr, sessions: sessions, working: 0);
        return card with { Card = card.Card with { PrimaryPr = "acme/app#42" } };
    }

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
    public void A_card_whose_status_says_merged_reached_PR_and_Merged(int sessions, string drawn)
    {
        var card = new BoardCardViewModel(Linked("Done", sessions: sessions) with { Status = _merged }, Ports);

        Assert.Equal(drawn, Drawn(card));
        Assert.Equal((true, true), (card.Stages[2].IsMerged, card.Stages[3].IsDone));
        Assert.Equal(("Merged · PR #42", "Merged", true), (card.StatusLine, card.DetailAgentStatus, card.IsStatusDone));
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
