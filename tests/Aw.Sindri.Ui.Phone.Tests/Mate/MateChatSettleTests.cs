using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Mate;

/// <summary>What a sent message says about itself (issue 5668): never "Sent" without Sindri saying so, and never another message's news.</summary>
[Lane(TestLane.Unit)]
public sealed class MateChatSettleTests
{
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly ChatTalk _chat;
    private MateMessagesView _view = new("a", "idle", []);
    private string? _outcome = "delivered";
    private int _reads;

    public MateChatSettleTests()
    {
        _chat = new ChatTalk(
            (_, _, _) =>
            {
                _reads++;
                return Task.FromResult<Result<MateMessagesView>>(_view);
            },
            (body, _) => Task.FromResult<Result<MateMessageResult>>(new MateMessageResult(body.Id, _outcome)),   // why: an older or newer Sindri may leave it out
            _clock, MateChatWords.Subject);
    }

    [Theory]
    [InlineData("delivered", "Sent")]
    [InlineData("sent", "Sent")]
    [InlineData("uncertain", "May not have arrived. Look in the terminal.")]
    [InlineData("queued", "May not have arrived. Look in the terminal.")]
    [InlineData(null, "May not have arrived. Look in the terminal.")]
    public void Only_a_known_good_answer_says_sent(string? outcome, string expected) => UiPump.Run(async () =>
    {
        _outcome = outcome;
        await Say("push it");

        Assert.EndsWith("· " + expected, Bubbles()[0].Caption, StringComparison.Ordinal);
        _chat.Shown(on: false);
    });

    // why: Sindri takes a secret out of the transcript, so the text that comes back isn't the one that was sent
    [Fact]
    public void A_scrubbed_message_settles_only_its_own_bubble() => UiPump.Run(async () =>
    {
        _outcome = "uncertain";
        await Say("close the branch");
        await Say("the key is abc, use it");

        _view = _view with { Messages = [new(1, "you", KnownInstants.Epoch, "the key is [REDACTED:token], use it")] };
        await Pass(1);

        Assert.Contains("May not have arrived", Bubbles().Single(static b => b.Text.StartsWith("close", StringComparison.Ordinal)).Caption, StringComparison.Ordinal);
        Assert.DoesNotContain("May not have arrived", Bubbles().Single(static b => b.Text.StartsWith("the key", StringComparison.Ordinal)).Caption, StringComparison.Ordinal);
        _chat.Shown(on: false);
    });

    [Fact]
    public void A_message_that_never_turns_up_is_waited_for_a_minute_and_then_read_calmly() => UiPump.Run(async () =>
    {
        await Say("push it");
        for (var i = 0; i < 70; i++)
        {
            await Pass(1);
        }

        var before = _reads;
        for (var i = 0; i < 20; i++)
        {
            await Pass(1);
        }

        Assert.Equal(4, _reads - before);
        _chat.Shown(on: false);
    });

    [Fact]
    public void The_reason_goes_when_the_text_changes() => UiPump.Run(async () =>
    {
        await Say("/clear");
        Assert.NotNull(_chat.Note);
        _chat.Draft = "/clear";   // why: the box writes its own text back
        Assert.NotNull(_chat.Note);

        _chat.Draft = "clear";

        Assert.Null(_chat.Note);
        _chat.Shown(on: false);
    });

    [Fact]
    public void Try_again_is_off_while_nothing_can_be_sent() => UiPump.Run(async () =>
    {
        await Say("push it");
        Assert.True(_chat.CanRetry);

        _view = _view with { State = "asking" };
        await Pass(1);

        Assert.False(_chat.CanRetry);
        _chat.Shown(on: false);
    });

    private List<ChatBubble> Bubbles() => [.. _chat.Lines.OfType<ChatBubble>()];

    private async Task Say(string text)
    {
        _chat.Shown(on: true);
        await Task.Yield();
        _chat.Draft = text;
        await _chat.Send.Run();
    }

    private async Task Pass(int seconds)
    {
        _clock.Advance(TimeSpan.FromSeconds(seconds));
        for (var i = 0; i < 5; i++)
        {
            await Task.Yield();
        }
    }
}
