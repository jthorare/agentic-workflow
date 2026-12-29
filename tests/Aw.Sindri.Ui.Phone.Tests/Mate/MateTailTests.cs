using System.Collections.ObjectModel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Phone.Chat;

namespace Aw.Sindri.Ui.Phone.Tests.Mate;

/// <summary>Only the end of a long chat is built (issue 6039).</summary>
[Lane(TestLane.Unit)]
public sealed class MateTailTests
{
    private readonly ObservableCollection<object> _lines = [.. Enumerable.Range(1, 100).Cast<object>()];
    private bool _follows = true;

    [Fact]
    public void It_starts_with_the_newest_and_takes_older_ones_in_order()
    {
        var tail = Tail();
        Assert.Equal(Numbers(71, 100), tail);
        Assert.Equal(70, tail.Hidden);

        tail.Older(20);
        Assert.Equal(Numbers(51, 100), tail);

        tail.Older(200);
        Assert.Equal(Numbers(1, 100), tail);
        Assert.Equal(0, tail.Hidden);
    }

    [Fact]
    public void A_page_put_in_above_is_not_built_by_itself()
    {
        var tail = Tail();
        tail.Older(100);

        _lines.Insert(0, -1);
        _lines.Insert(0, -2);

        Assert.Equal(100, tail.Count);
        Assert.Equal(2, tail.Hidden);
    }

    [Fact]
    public void New_lines_push_old_ones_out_only_while_following()
    {
        var tail = Tail();

        _lines.Add(101);
        Assert.Equal(Numbers(72, 101), tail);

        _follows = false;
        _lines.Add(102);
        Assert.Equal(Numbers(72, 102), tail);

        _follows = true;
        _lines.Add(103);
        Assert.Equal(31, tail.Count);
    }

    [Fact]
    public void It_takes_what_moves_and_what_goes()
    {
        var tail = Tail();

        _lines.Move(99, 98);
        _lines.RemoveAt(1);
        _lines.RemoveAt(_lines.Count - 3);

        Assert.Equal(_lines.TakeLast(tail.Count), tail);
        Assert.Equal(_lines.Count, tail.Hidden + tail.Count);
    }

    [Fact]
    public void It_fills_from_an_empty_chat_up_to_its_size()
    {
        _lines.Clear();
        var tail = Tail();

        for (var i = 1; i <= 50; i++)
        {
            _lines.Add(i);
        }

        Assert.Equal(Numbers(21, 50), tail);
    }

    [Fact]
    public void An_emptied_chat_empties_it()
    {
        var tail = Tail();

        _lines.Clear();

        Assert.Empty(tail);
        Assert.Equal(0, tail.Hidden);
    }

    [Fact]
    public void Once_detached_it_hears_nothing()
    {
        var tail = Tail();

        tail.Detach();
        _lines.Add(101);

        Assert.Equal(Numbers(71, 100), tail);
    }

    private static IEnumerable<object> Numbers(int from, int to) => Enumerable.Range(from, to - from + 1).Cast<object>();

    private ChatTail Tail() => new(_lines, () => _follows, 30);
}
