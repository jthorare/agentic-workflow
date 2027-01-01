using System.Collections;
using System.Collections.ObjectModel;
using System.Globalization;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>A list follows what was read with work that grows with the list, not with its square, and keeps the object of a card that stayed.</summary>
[Trait("Lane", "unit")]
public sealed class ShownCardsTests
{
    private const int Many = 500;

    // What the scan by reference that was here before read for a list that had not changed: 1 + 2 + ... + 500 cards, and a copy of the list.
    private const int Scanned = (Many * (Many + 1) / 2) + Many;

    [Fact]
    public void Five_hundred_unchanged_cards_cost_a_tenth_of_the_scan_and_change_nothing()
    {
        var before = Cards(Enumerable.Range(0, Many));
        var shown = new Counted([.. before]);
        var keys = 0;

        shown.Follow(Cards(Enumerable.Range(0, Many)), card =>
        {
            keys++;
            return card.Id;
        });

        Assert.InRange(shown.Reads, 0, Scanned / 10);
        Assert.InRange(shown.Reads, 0, 2 * Many);
        Assert.InRange(keys, 0, 2 * Many);
        Assert.Equal(0, shown.Writes);
        Assert.Equal(before, shown, ReferenceEqualityComparer.Instance);
    }

    [Theory]
    [InlineData("reversed")]
    [InlineData("first goes last")]
    [InlineData("one new at the front")]
    [InlineData("another board")]
    public void A_changed_list_of_five_hundred_is_followed_in_linear_reads(string change)
    {
        var old = Enumerable.Range(0, Many);
        int[] next = change switch
        {
            "reversed" => [.. old.Reverse()],
            "first goes last" => [.. old.Skip(1), 0],
            "one new at the front" => [Many, .. old],
            _ => [.. old.Select(static n => n + Many)],
        };
        var shown = new Counted([.. Cards(old)]);

        shown.Follow(Cards(next), static card => card.Id);

        Assert.InRange(shown.Reads, 0, 4 * Many);
        Assert.Equal(next.Select(Id), shown.Select(static c => c.Id), StringComparer.Ordinal);
    }

    [Fact]
    public void One_card_that_goes_to_the_end_moves_alone()
    {
        var shown = new Counted([.. Cards(Enumerable.Range(0, Many))]);

        shown.Follow(Cards([.. Enumerable.Range(1, Many - 1), 0]), static card => card.Id);

        Assert.Equal(2, shown.Writes);
    }

    [Fact]
    public void A_card_that_stayed_is_the_same_object_and_one_that_went_is_let_go()
    {
        var shown = new ObservableCollection<Card>(Cards([1, 2, 2, 3]));
        var before = shown.ToArray();
        var read = Cards([4, 2, 1, 2, 2]);

        shown.Follow(read, static card => card.Id);

        Assert.Equal([read[0], before[1], before[0], before[2], read[4]], shown, ReferenceEqualityComparer.Instance);
    }

    [Fact]
    public void Every_small_change_ends_in_what_was_read_with_the_old_objects()
    {
        // All lists of up to four cards out of three, to all others: new, gone, moved and doubled cards.
        var lists = Enumerable.Range(0, 5).SelectMany(static length => Lists(length)).ToList();
        foreach (var (from, to) in lists.SelectMany(_ => lists, static (a, b) => (a, b)))
        {
            var shown = new ObservableCollection<Card>(Cards(from));
            var before = shown.ToList();

            shown.Follow(Cards(to), static card => card.Id);

            Assert.Equal(to.Select(Id), shown.Select(static c => c.Id), StringComparer.Ordinal);
            var kept = to.GroupBy(static n => n).Sum(g => Math.Min(g.Count(), from.Count(n => n == g.Key)));
            Assert.Equal(kept, shown.Count(card => before.Contains(card, ReferenceEqualityComparer.Instance)));
        }
    }

    private static IEnumerable<int[]> Lists(int length) =>
        length == 0 ? [[]] : Lists(length - 1).SelectMany(static rest => Enumerable.Range(0, 3).Select(n => (int[])[.. rest, n]));

    private static Card[] Cards(IEnumerable<int> ids) => [.. ids.Select(static n => new Card(Id(n)))];

    private static string Id(int n) => n.ToString(CultureInfo.InvariantCulture);

    private sealed record Card(string Id);

    // A list that counts how often a card is read from it and how often it is changed.
    private sealed class Counted(List<Card> cards) : IList<Card>
    {
        public int Reads { get; private set; }

        public int Writes { get; private set; }

        public int Count => cards.Count;

        public bool IsReadOnly => false;

        public Card this[int index]
        {
            get
            {
                Reads++;
                return cards[index];
            }
            set => throw new NotSupportedException();
        }

        public void Insert(int index, Card item)
        {
            Writes++;
            cards.Insert(index, item);
        }

        public void RemoveAt(int index)
        {
            Writes++;
            cards.RemoveAt(index);
        }

        public IEnumerator<Card> GetEnumerator()
        {
            foreach (var card in cards)
            {
                Reads++;
                yield return card;
            }
        }

        public void CopyTo(Card[] array, int arrayIndex)
        {
            Reads += cards.Count;
            cards.CopyTo(array, arrayIndex);
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public void Add(Card item) => throw new NotSupportedException();

        public void Clear() => throw new NotSupportedException();

        public bool Contains(Card item) => throw new NotSupportedException();

        public int IndexOf(Card item) => throw new NotSupportedException();

        public bool Remove(Card item) => throw new NotSupportedException();
    }
}
