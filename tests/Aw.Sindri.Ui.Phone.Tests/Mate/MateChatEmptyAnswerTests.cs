using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Mate;

/// <summary>An answer without a message that says older ones exist (issue 6958): every poll gets the same, and nothing may pile up.</summary>
[Lane(TestLane.Unit)]
public sealed class MateChatEmptyAnswerTests
{
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly List<long> _asked = [];
    private readonly List<long?> _polled = [];
    private readonly ChatTalk _chat;
    private MateMessagesView _view = Empty(before: 500);

    public MateChatEmptyAnswerTests()
    {
        _chat = new ChatTalk(
            (after, _, _) =>
            {
                _polled.Add(after);
                return Task.FromResult<Result<MateMessagesView>>(_view);
            },
            static (body, _) => Task.FromResult<Result<MateMessageResult>>(new MateMessageResult(body.Id, "delivered")),
            _clock, MateChatWords.Subject)
        {
            ReadOlder = (before, _, _) =>
            {
                _asked.Add(before);
                return Task.FromResult<Result<MateMessagesView>>(new MateMessagesView("a", "idle", [Said(100)], Earlier: true, Before: 100));
            },
        };
    }

    [Fact]
    public void Polls_add_nothing_and_the_phone_goes_on_from_the_answers_place() => UiPump.Run(async () =>
    {
        await Open();
        // what Sindri answers to a read after a place
        _view = _view with { Earlier = false, Before = null };
        await Poll();
        Assert.Empty(_chat.Lines);
        Assert.Equal((null, null), (_chat.Status, _chat.Start));
        // why: asked without a place, more new messages than one read holds would leave a hole that nothing shows
        Assert.Equal([null, 500L], _polled);

        await _chat.LoadOlder();
        await Poll();
        await _chat.LoadOlder();

        Assert.Equal([500L, 100], _asked);
        Assert.Equal("message 100", Assert.IsType<ChatBubble>(_chat.Lines[0]).Text);
        Assert.DoesNotContain(_chat.Lines, static l => l is ChatDivider);
        _chat.Shown(on: false);
    });

    [Fact]
    public void Without_a_place_it_says_once_where_the_rest_is() => UiPump.Run(async () =>
    {
        _view = Empty(before: null);
        await Open();
        await Poll();

        Assert.Empty(_chat.Lines);
        Assert.Equal(ChatWords.Older, _chat.Start);
        _chat.Shown(on: false);
    });

    [Theory]
    [InlineData(false, ChatWords.LeftOut)]
    [InlineData(true, ChatWords.Older)]
    public void A_divider_never_stands_twice_in_a_row(bool newConversation, string words) => UiPump.Run(async () =>
    {
        _view = new MateMessagesView("a", "idle", [Said(9)]);
        await Open();
        _view = Empty(before: 500) with { Conversation = newConversation ? "b" : "a" };
        await Poll();
        await Poll();

        Assert.Equal(words, Assert.IsType<ChatDivider>(_chat.Lines[^1]).Text);
        _ = Assert.Single(_chat.Lines.OfType<ChatDivider>(), d => string.Equals(d.Text, words, StringComparison.Ordinal));
        _chat.Shown(on: false);
    });

    private static MateMessagesView Empty(long? before) => new("a", "idle", [], Earlier: true, Before: before);

    private static MateMessageView Said(long seq) => new(seq, "mate", KnownInstants.Epoch, "message 100");

    private async Task Open()
    {
        _chat.Shown(on: true);
        await Task.Yield();
    }

    private async Task Poll()
    {
        _clock.Advance(TimeSpan.FromSeconds(5));
        for (var i = 0; i < 5; i++)
        {
            await Task.Yield();
        }
    }
}
