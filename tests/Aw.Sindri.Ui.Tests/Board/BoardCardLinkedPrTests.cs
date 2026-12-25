using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>A pull request that was linked by hand, on a board whose pull requests Sindri does not read: the served card names it and holds no state for it.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardLinkedPrTests
{
    private const string Unknown = "PR state unknown";

    private static BoardCardPorts Ports => new(static (_, _) => Task.FromResult<Error?>(null), static (_, _) => Task.FromResult(true));

    [Fact]
    public void A_linked_pull_request_with_no_state_shows_its_number_and_link_and_says_that_the_state_is_unknown()
    {
        var card = Linked("acme/app#42");

        Assert.Equal(("acme/app#42", "#42", "Pull requests (1)"), (card.PrText, card.PrNumberText, card.PullRequestsHeadText));
        Assert.Equal((true, "https://github.com/acme/app/pull/42"), (card.CanOpenLink, card.LinkText));
        Assert.Contains(card.Chips, static c => string.Equals(c.Text, Unknown, StringComparison.Ordinal) && c.Tone == BoardTone.Neutral);
        Assert.Contains("acme/app#42, " + Unknown, card.Name, StringComparison.Ordinal);
        Assert.False(card.HasPr);   // nobody knows that it is open, so the board does not count it as an open one
    }

    [Fact]
    public void A_card_with_a_linked_pull_request_offers_no_Start_and_its_PR_step_is_reached()
    {
        var card = Linked("acme/app#42");

        Assert.False(card.ShowStart);
        Assert.Equal([BoardStageState.Done, BoardStageState.Pending, BoardStageState.Done, BoardStageState.Unknown], card.Stages.Select(static s => s.State));
    }

    [Fact]
    public void A_done_card_keeps_the_number_and_the_link_and_does_not_say_that_the_state_is_unknown()
    {
        var card = Linked("acme/app#42", "Done");

        Assert.Equal(("acme/app#42", true), (card.PrText, card.CanOpenLink));
        Assert.DoesNotContain(card.Chips, static c => string.Equals(c.Text, Unknown, StringComparison.Ordinal));
    }

    [Fact]
    public void A_reference_that_is_no_GitHub_pull_request_shows_as_text_with_no_link()
    {
        var card = Linked("acme/app/../../evil#42");

        Assert.Equal(("acme/app/../../evil#42", false), (card.PrText, card.CanOpenLink));
    }

    [Fact]
    public void The_state_takes_the_place_of_the_note_when_Sindri_reads_it_and_an_unlinked_card_offers_Start_again()
    {
        var card = Linked("acme/app#42");

        card.Update(BoardSamples.Card("crd_1", "In Review", "Fix the login", BoardSamples.Pr(42)));
        Assert.Equal((true, "acme/app#42 · sam"), (card.HasPr, card.PrText));
        Assert.DoesNotContain(card.Chips, static c => string.Equals(c.Text, Unknown, StringComparison.Ordinal));

        card.Update(BoardSamples.Card("crd_1", "In Review", "Fix the login"));
        Assert.Equal((true, string.Empty, false), (card.ShowStart, card.PrText, card.CanOpenLink));
    }

    private static BoardCardViewModel Linked(string pr, string column = "In Review")
    {
        var served = BoardSamples.Card("crd_1", column, "Fix the login");
        return new BoardCardViewModel(served with { Card = served.Card with { PrimaryPr = pr } }, Ports);
    }
}
