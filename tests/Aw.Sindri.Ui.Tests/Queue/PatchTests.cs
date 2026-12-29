using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Tests.Queue;

/// <summary>Bringing a bound list to a new content in place, around the one item that must not be moved because its controls hold focus.</summary>
[Lane(TestLane.Unit)]
public sealed class PatchTests
{
    // The letters a list holds, the letters it should hold, and the one that stays; each letter is one instance.
    [Theory]
    [InlineData("ab", "ba", "b")]
    [InlineData("acb", "abc", "b")]
    [InlineData("abcd", "dcba", "c")]
    [InlineData("abc", "xbya", "b")]
    [InlineData("abc", "cab", "a")]
    [InlineData("bac", "acb", "b")]
    [InlineData("", "ab", "b")]
    [InlineData("abc", "", "b")]
    [InlineData("ab", "bc", "a")]
    public void The_list_ends_in_the_new_order_and_the_item_that_stays_is_never_moved(string before, string after, string stays)
    {
        var made = new Dictionary<char, string>();
        var list = new ObservableCollection<string>(before.Select(Item));
        var moved = new List<object?>();
        list.CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Move)
            {
                moved.AddRange(e.OldItems!.Cast<object?>());   // why: a move always carries the moved items
            }
        };

        Patch.To(list, [.. after.Select(Item)], Item(stays[0]));

        Assert.Equal(after, string.Concat(list));
        Assert.DoesNotContain(Item(stays[0]), moved);

        string Item(char letter) => made.TryGetValue(letter, out var item) ? item : made[letter] = letter.ToString();
    }

    [Fact]
    public void The_same_content_changes_nothing()
    {
        string[] items = ["a", "b"];
        var list = new ObservableCollection<string>(items);
        var changes = 0;
        list.CollectionChanged += (_, _) => changes++;

        Patch.To(list, items, items[1]);

        Assert.Equal(0, changes);
    }

    // why: the view builds a moved item's controls again, so an item that goes far down the list must not move all the ones it passes (issue 5742)
    [Theory]
    [InlineData("abcdefgh", "bcdefgha", 1)]
    [InlineData("abcdefgh", "habcdefg", 1)]
    [InlineData("abcdefgh", "bcdafghe", 2)]
    [InlineData("abcdefgh", "bcxdefga", 1)]
    [InlineData("abcdefgh", "cdefgha", 1)]
    [InlineData("abcd", "dcba", 3)]
    public void Only_the_items_that_changed_places_are_moved(string before, string after, int moves)
    {
        var items = before.Concat(after).Distinct().ToDictionary(static c => c, static c => c.ToString());
        var list = new ObservableCollection<string>(before.Select(c => items[c]));
        var moved = 0;
        list.CollectionChanged += (_, e) => moved += e.Action == NotifyCollectionChangedAction.Move ? 1 : 0;

        Patch.To(list, [.. after.Select(c => items[c])]);

        Assert.Equal((after, moves), (string.Concat(list), moved));
    }

    [Fact]
    public void Every_order_of_five_items_is_reached_around_any_item_that_stays()
    {
        string[] items = ["a", "b", "c", "d", "e"];
        foreach (var target in Orders(items))
        {
            foreach (var stays in items)
            {
                var list = new ObservableCollection<string>(items);
                var moved = new List<string>();
                list.CollectionChanged += (_, e) => moved.AddRange(e.OldItems?.Cast<string>() ?? []);

                Patch.To(list, target, stays);

                Assert.Equal(target, list, StringComparer.Ordinal);
                Assert.DoesNotContain(stays, moved, StringComparer.Ordinal);
                Assert.Distinct(moved, StringComparer.Ordinal);
            }
        }

        static IEnumerable<string[]> Orders(string[] rest) =>
            rest.Length == 0 ? [[]] : rest.SelectMany(first => Orders([.. rest.Where(r => !ReferenceEquals(r, first))]).Select(after => (string[])[first, .. after]));
    }

    [Fact]
    public void An_item_listed_twice_ends_up_as_often_as_asked()
    {
        const string A = "a", B = "b";
        var list = new ObservableCollection<string>([A, B, A]);

        Patch.To(list, [B, A]);
        var once = string.Concat(list);
        Patch.To(list, [A, B, A]);

        Assert.Equal(("ba", "aba"), (once, string.Concat(list)));
    }
}
