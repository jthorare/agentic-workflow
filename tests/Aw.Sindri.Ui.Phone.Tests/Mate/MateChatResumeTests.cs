using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Mate;

/// <summary>A restarted Mate that resumed its conversation (issue 5966): the chat goes on, and nothing shows twice.</summary>
[Lane(TestLane.Unit)]
public sealed class MateChatResumeTests
{
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly List<(long? After, string? Conversation)> _reads = [];
    private readonly List<MateMessageBody> _sent = [];
    private readonly ChatTalk _chat;
    private MateMessagesView _view = new("a", "idle", [new MateMessageView(7, "mate", KnownInstants.Epoch, "Hello.")]);

    public MateChatResumeTests()
    {
        _chat = new ChatTalk(
            (after, conversation, _) =>
            {
                _reads.Add((after, conversation));
                return Task.FromResult<Result<MateMessagesView>>(_view);
            },
            (body, _) =>
            {
                _sent.Add(body);
                return Task.FromResult<Result<MateMessageResult>>(new MateMessageResult(body.Id, "delivered"));
            },
            _clock, MateChatWords.Subject);
    }

    [Fact]
    public void The_chat_goes_on_without_a_divider() => UiPump.Run(async () =>
    {
        await Open();
        _view = Resumed(new MateMessageView(9, "mate", KnownInstants.Epoch, "I'm back."));
        await Pass(5);
        await Pass(5);

        Assert.Equal(["Hello.", "I'm back."], Texts(), StringComparer.Ordinal);
        Assert.Equal((9L, "b"), _reads[^1]);
        _chat.Shown(on: false);
    });

    [Fact]
    public void A_text_typed_before_goes_out_with_one_tap() => UiPump.Run(async () =>
    {
        await Open();
        _chat.Draft = "go on";
        _view = Resumed();
        await Pass(5);
        await _chat.Send.Run();

        Assert.Equal(("go on", "b"), (Assert.Single(_sent).Text, _sent[0].Conversation));
        _chat.Shown(on: false);
    });

    [Fact]
    public void A_message_of_yours_still_finds_its_place() => UiPump.Run(async () =>
    {
        await Open();
        _chat.Draft = "push it";
        await _chat.Send.Run();
        _view = Resumed(new MateMessageView(8, "you", KnownInstants.Epoch, "push it"));
        await Pass(5);

        Assert.Equal(["Hello.", "push it"], Texts(), StringComparer.Ordinal);
        _chat.Shown(on: false);
    });

    private static MateMessagesView Resumed(params MateMessageView[] messages) => new("b", "idle", messages, Continues: true);

    private IEnumerable<string> Texts() => _chat.Lines.Select(static l => l is ChatBubble b ? b.Text : ((ChatDivider)l).Text);

    private async Task Open()
    {
        _chat.Shown(on: true);
        await Pass(0);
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
