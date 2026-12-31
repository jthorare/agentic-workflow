using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.SessionPage;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Chat;

/// <summary>A message nobody knows arrived is looked for in older pages too (issue 7128).</summary>
[Lane(TestLane.Unit)]
public sealed class ChatLinesOlderTests
{
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);

    [Fact]
    public void An_older_page_that_holds_it_settles_it_and_the_same_words_from_before_do_not()
    {
        var lines = new ChatLines(_clock, SessionWords.Subject);
        var mine = ChatBubble.Mine(ChatBubble.NewId(_clock), "go on", _clock, static _ => Task.CompletedTask);
        mine.Say(ChatWords.Sending);
        mine.Say(SessionWords.Lost, canRetry: true, doubtful: true);
        mine.After = 1;
        lines.Hold(mine);

        lines.Prepend([new MateMessageView(1, "you", KnownInstants.Epoch.AddHours(-1), "go on")]);
        _ = Assert.Single(lines.Open);

        lines.Prepend([new MateMessageView(2, "you", KnownInstants.Epoch, "go on")]);

        Assert.Empty(lines.Open);
        Assert.Equal(2, lines.All.Count);
        Assert.False(mine.CanRetry);
    }
}
