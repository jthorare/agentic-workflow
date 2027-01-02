using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A run is named by the card its trigger points at (issue 6443).</summary>
public sealed class RunSubjectTests
{
    private const string ByAnAgent = """{"kind":"manual","payload":{"cardId":"crd_1"}}""";
    private static readonly BoardCardRow _card = new(BoardCardId.From("crd_1"), BoardId.From("repo:a:b"), "To Do", "Fix the cart", "ENG-7", PrimaryPr: null, HandsOff: false, 1, DateTimeOffset.UnixEpoch);

    [Theory, Trait("Lane", "unit")]
    [InlineData(ByAnAgent)]
    [InlineData("""{"kind":"board_binding","cardId":"crd_1","payload":{}}""")]
    [InlineData("""{"kind":"rerun","original":{"kind":"manual","payload":{"cardId":"crd_1"}}}""")]
    public void The_card_is_read_from_every_trigger_that_names_one_gh6443(string trigger) =>
        Assert.Equal(_card.Id, RunSubject.CardOf(trigger));

    [Fact, Trait("Lane", "unit")]
    public void A_run_reads_as_its_cards_key_and_title_gh6443()
    {
        Assert.Equal("ENG-7 Fix the cart", RunSubject.Of(ByAnAgent, _card));
        Assert.Equal("a/b#3 Fix the cart", RunSubject.Of(ByAnAgent, _card with { IssueKey = null, PrimaryPr = "a/b#3" }));
        Assert.Equal("ENG-7 Old title", RunSubject.Of("""{"kind":"board_binding","cardId":"crd_1","payload":{"issueKey":"ENG-7","title":"Old title"}}""", card: null));
        Assert.Null(RunSubject.Of("""{"kind":"schedule"}""", card: null));
        Assert.Null(RunSubject.Of("not json", card: null));
    }
}
