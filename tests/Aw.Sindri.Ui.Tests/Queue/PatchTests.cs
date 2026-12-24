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
}
