using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Mate;

/// <summary>A long chat stays quick to draw (issue 5668): the phone keeps the last 100 messages, and a very long one shows its start until a tap.</summary>
[Lane(TestLane.Unit)]
public sealed class MateChatLongTests
{
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);

    [Fact]
    public void The_phone_keeps_100_messages_and_says_where_older_ones_are()
    {
        var lines = Lines(130);

        Assert.Equal(101, lines.All.Count);
        Assert.Equal(MateChatWords.Older, Assert.IsType<MateDivider>(lines.All[0]).Text);
        Assert.Equal("message 31", Assert.IsType<MateBubble>(lines.All[1]).Text);
    }

    [Fact]
    public void A_hundred_messages_need_no_such_line()
    {
        var lines = Lines(100);

        Assert.Equal(100, lines.All.Count);
        Assert.Equal("message 1", Assert.IsType<MateBubble>(lines.All[0]).Text);
    }

    [Fact]
    public void Your_own_messages_count_once_they_arrived()
    {
        var lines = Lines(100);
        for (var i = 101; i <= 105; i++)
        {
            var text = Text(i);
            lines.Hold(MateBubble.Mine(MateBubble.NewId(_clock), text, _clock, static _ => Task.CompletedTask));
            _ = lines.Take([new MateMessageView(i, "you", KnownInstants.Epoch, text)], i - 1);
        }

        Assert.Equal(101, lines.All.Count);
        Assert.Equal("message 6", Assert.IsType<MateBubble>(lines.All[1]).Text);
    }

    [Theory]
    [InlineData(2000, false, 2000)]
    [InlineData(2001, true, 2001)]
    [InlineData(20000, true, 2001)]
    public void A_long_message_shows_its_start_until_a_tap(int length, bool isLong, int shown)
    {
        var bubble = Bubble(new string('a', length));

        Assert.Equal((isLong, shown), (bubble.IsLong, bubble.Shown.Length));
        bubble.ShowAll.Execute(parameter: null);
        Assert.Equal((false, length), (bubble.IsLong, bubble.Shown.Length));
    }

    [Fact]
    public void The_cut_never_splits_a_character()
    {
        var bubble = Bubble(new string('a', 1999) + "\U0001F600 and more");

        Assert.Equal(new string('a', 1999) + "…", bubble.Shown);
    }

    private static string Text(int i) => "message " + i.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private MateBubble Bubble(string text) => new(new MateMessageView(1, "mate", KnownInstants.Epoch, text), _clock);

    private MateLines Lines(int count)
    {
        var lines = new MateLines(_clock);
        _ = lines.Take([.. Enumerable.Range(1, count).Select(static i => new MateMessageView(i, "mate", KnownInstants.Epoch, Text(i)))], after: null);
        return lines;
    }
}
