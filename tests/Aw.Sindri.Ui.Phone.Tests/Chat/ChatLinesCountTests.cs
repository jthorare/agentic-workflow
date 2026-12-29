using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.SessionPage;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Chat;

/// <summary>A chat counts each message once, not all of them again for every new one.</summary>
[Lane(TestLane.Unit)]
public sealed class ChatLinesCountTests
{
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);

    [Fact]
    public void Opening_a_chat_of_500_counts_500()
    {
        var lines = new ChatLines(_clock, SessionWords.Subject);

        _ = lines.Take([.. Enumerable.Range(1, 500).Select(static i => Said(i))], after: null);

        Assert.True(lines.IsFull);
        Assert.Equal(500, lines.LinesCounted);
    }

    // why: the count has to follow every way a line comes and goes
    [Fact]
    public void The_count_follows_lines_that_come_and_go()
    {
        var lines = new ChatLines(_clock, SessionWords.Subject);
        var mine = ChatBubble.Mine(ChatBubble.NewId(_clock), "go on", _clock, static _ => Task.CompletedTask);
        var back = ChatBubble.Mine(ChatBubble.NewId(_clock), "never left", _clock, static _ => Task.CompletedTask);
        lines.Divide("a divider is no message");
        _ = lines.Take([Said(1000)], after: null);
        lines.Hold(back);
        lines.Drop(back);
        lines.Drop(back);
        lines.Hold(mine);

        // the older page holds mine: it moves up and is one message, not two
        Assert.Equal(1, lines.Prepend([new MateMessageView(1, "you", KnownInstants.Epoch, "go on")]));
        Assert.Equal(498, lines.Prepend([.. Enumerable.Range(2, 600).Select(static i => Said(i))]));

        Assert.True(lines.IsFull);
        Assert.Equal(500, lines.All.OfType<ChatBubble>().Count());

        _ = lines.Take([Said(1001), Said(1002)], 1000);

        Assert.Equal(500, lines.All.OfType<ChatBubble>().Count());
    }

    private static MateMessageView Said(int i) => new(i, "mate", KnownInstants.Epoch, "said");
}
