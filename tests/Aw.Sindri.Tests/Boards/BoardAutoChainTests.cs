using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Tests.Boards;

/// <summary>How often a card may enter a column on its own before a person has to move it.</summary>
[Trait("Lane", "unit")]
public sealed class BoardAutoChainTests
{
    private const string Person = "human:ui";
    private const string Session = "session:mcp";
    private const string Review = "Review";
    private const string Address = "Address review";

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void A_column_with_no_limit_of_its_own_stops_at_the_second_entry(int before, bool stops)
    {
        var history = Rounds(before);

        Assert.Equal(stops, BoardAutoChain.Stops(history, Review, entered: false));
        Assert.Equal(stops, BoardAutoChain.Stops(history, Review, entered: false, maxEntries: 1));
    }

    [Theory]
    [InlineData(Review, 0, false)]
    [InlineData(Review, 1, false)]
    [InlineData(Review, 2, false)]
    [InlineData(Review, 3, true)]
    [InlineData(Address, 0, false)]
    [InlineData(Address, 1, false)]
    [InlineData(Address, 2, false)]
    [InlineData(Address, 3, true)]
    public void A_limit_of_three_lets_three_entries_through_and_stops_the_fourth(string column, int before, bool stops) =>
        Assert.Equal(stops, BoardAutoChain.Stops(Rounds(before), column, entered: false, maxEntries: 3));

    [Theory]
    [InlineData(3, false)]
    [InlineData(4, true)]
    public void An_entry_that_already_happened_does_not_count_against_itself(int entries, bool stops) =>
        Assert.Equal(stops, BoardAutoChain.Stops(Rounds(entries), Review, entered: true, maxEntries: 3));

    [Fact]
    public void A_persons_move_starts_the_count_again()
    {
        var history = Rounds(3);
        history.Add(Line(history.Count + 1, Address, Person));

        Assert.False(BoardAutoChain.Stops(history, Review, entered: false, maxEntries: 3));
        Assert.False(BoardAutoChain.Stops(history, Review, entered: false));
    }

    [Fact]
    public void A_limit_below_one_is_refused() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => BoardAutoChain.Stops([], Review, entered: false, maxEntries: 0));

    // a person put the card into Review; then it went to Address review and back on its own, that many times
    private static List<BoardCardHistoryRow> Rounds(int rounds)
    {
        List<BoardCardHistoryRow> history = [Line(1, Review, Person)];
        for (var round = 0; round < rounds; round++)
        {
            history.Add(Line(history.Count + 1, Address, Session));
            history.Add(Line(history.Count + 1, Review, Session));
        }

        return history;
    }

    private static BoardCardHistoryRow Line(long sequence, string column, string actor) =>
        new(BoardCardId.From("crd-1"), BoardId.From("brd-1"), sequence, DateTimeOffset.UnixEpoch.AddSeconds(sequence), actor, BoardCardChange.Moved) { Column = column };
}
