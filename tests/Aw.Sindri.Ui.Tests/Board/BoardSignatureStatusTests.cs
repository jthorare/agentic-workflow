using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>A card is drawn again only when its signature changed, so the status line must be part of it.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardSignatureStatusTests
{
    private static readonly CardStatusView _status = new("Running", "active", "Build · step 3 of 6", BoardSamples.Noon);

    [Fact]
    public void A_new_status_changes_the_signature_of_every_kind_of_card()
    {
        var card = BoardSamples.Card("crd_1", "To Do", "Spec");
        var pr = new BoardPrOnlyCardView(new BoardPrStatusView("acme/app#7", "Fix", Author: null, Url: null, Draft: false, Review: null, Ci: null, Conflict: null, BoardSamples.Noon, Radar: null, Additions: null, Deletions: null), "In Review");
        var session = new BoardSessionOnlyCardView("sess:claude-code/s1", "In Progress", "Spec");

        Assert.NotEqual(BoardSignature.Of(card), BoardSignature.Of(card with { Status = _status }), StringComparer.Ordinal);
        Assert.NotEqual(BoardSignature.Of(pr), BoardSignature.Of(pr with { Status = _status }), StringComparer.Ordinal);
        Assert.NotEqual(BoardSignature.Of(session), BoardSignature.Of(session with { Status = _status }), StringComparer.Ordinal);
    }
    [Fact, Trait("Lane", "unit")]
    public void A_merge_a_close_and_a_past_agent_each_change_the_signature_of_a_card()
    {
        var card = BoardSamples.Card("crd_1", "In Review", "Spec");
        string[] drawn = [BoardSignature.Of(card), BoardSignature.Of(card with { PrMerged = true }), BoardSignature.Of(card with { PrMerged = false }), BoardSignature.Of(card with { HadAgent = true })];

        Assert.Equal(4, drawn.Distinct(StringComparer.Ordinal).Count());
    }
}
