using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Mate;

/// <summary>Reading back to the start of the conversation (issue 6039): page by page, one request at a time, and never a message twice.</summary>
[Lane(TestLane.Unit)]
public sealed class MateChatOlderTests
{
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly List<(long Before, string Conversation)> _asked = [];
    private readonly Queue<Task<Result<MateMessagesView>>> _pages = [];
    private readonly ChatTalk _chat;
    private Result<MateMessagesView> _view = Newest(101, 150);

    public MateChatOlderTests()
    {
        _chat = new ChatTalk(
            (_, _, _) => Task.FromResult(_view),
            static (body, _) => Task.FromResult<Result<MateMessageResult>>(new MateMessageResult(body.Id, "delivered")),
            _clock, MateChatWords.Subject)
        {
            ReadOlder = (before, conversation, _) =>
            {
                _asked.Add((before, conversation));
                return _pages.Dequeue();
            },
        };
    }

    [Fact]
    public void Each_page_goes_before_the_oldest_until_the_start() => UiPump.Run(async () =>
    {
        await Open();
        Answer(Page(51, 100, earlier: true, before: 51));
        Answer(Page(1, 50));

        await _chat.LoadOlder();
        await _chat.LoadOlder();
        await _chat.LoadOlder();

        Assert.Equal([(101L, "a"), (51L, "a")], _asked);
        Assert.Equal(Numbers(1, 150), Said(), StringComparer.Ordinal);
        Assert.Equal((null, null), (_chat.Start, _chat.OlderNote));
        _chat.Shown(on: false);
    });

    [Fact]
    public void Only_one_request_is_on_its_way() => UiPump.Run(async () =>
    {
        await Open();
        var late = new TaskCompletionSource<Result<MateMessagesView>>();
        _pages.Enqueue(late.Task);

        var first = _chat.LoadOlder();
        await _chat.LoadOlder();
        late.SetResult(Page(51, 100, earlier: true, before: 51));
        await first;

        _ = Assert.Single(_asked);
        Assert.Equal(100, _chat.Lines.Count);
        _chat.Shown(on: false);
    });

    [Fact]
    public void An_empty_page_goes_on_from_its_lower_place() => UiPump.Run(async () =>
    {
        await Open();
        Answer(Page(1, 0, earlier: true, before: 90));
        Answer(Page(1, 0, earlier: true, before: 80));
        Answer(Page(31, 79, earlier: true, before: 31));

        await _chat.LoadOlder();

        Assert.Equal([101L, 90, 80], _asked.Select(static a => a.Before));
        Assert.Equal(99, _chat.Lines.Count);
        _chat.Shown(on: false);
    });

    [Fact]
    public void Ten_empty_pages_wait_for_the_next_scroll() => UiPump.Run(async () =>
    {
        await Open();
        for (var before = 100; before > 89; before--)
        {
            Answer(Page(1, 0, earlier: true, before: before));
        }

        await _chat.LoadOlder();
        await _chat.LoadOlder();
        Assert.Equal(10, _asked.Count);
        // why: nothing failed, so it must not say so
        Assert.Equal(("Scroll up to load more.", true), (_chat.OlderNote, _chat.HasOlderFailed));

        _chat.AllowOlder();
        _pages.Clear();
        Answer(Page(1, 50));
        await _chat.LoadOlder();

        Assert.Equal(91, _asked[^1].Before);
        _chat.Shown(on: false);
    });

    // why: an older Sindri ignores 'before' and answers the newest ones
    [Fact]
    public void An_older_sindri_adds_nothing_and_says_where_the_rest_is() => UiPump.Run(async () =>
    {
        await Open();
        Answer(Newest(101, 150));

        await _chat.LoadOlder();
        _chat.AllowOlder();
        await _chat.LoadOlder();

        _ = Assert.Single(_asked);
        Assert.Equal(Numbers(101, 150), Said(), StringComparer.Ordinal);
        Assert.Equal((ChatWords.Older, null), (_chat.Start, _chat.OlderNote));
        _chat.Shown(on: false);
    });

    [Fact]
    public void A_place_that_is_gone_ends_the_reading() => UiPump.Run(async () =>
    {
        await Open();
        Answer(new Error("SND-MATE-014", ErrorKind.Conflict, "This place in the conversation can't be used"));

        await _chat.LoadOlder();
        _chat.AllowOlder();
        await _chat.LoadOlder();

        _ = Assert.Single(_asked);
        Assert.Equal((ChatWords.Older, null), (_chat.Start, _chat.OlderNote));
        _chat.Shown(on: false);
    });

    [Fact]
    public void A_failed_read_is_tried_once_more_on_the_next_scroll() => UiPump.Run(async () =>
    {
        await Open();
        Answer(SindriUiErrors.Unreachable.With("the link dropped"));

        await _chat.LoadOlder();
        await _chat.LoadOlder();
        Assert.Equal((1, ChatWords.OlderFailed), (_asked.Count, _chat.OlderNote));

        _chat.AllowOlder();
        Answer(Page(1, 100));
        await _chat.LoadOlder();

        Assert.Equal(2, _asked.Count);
        Assert.Null(_chat.OlderNote);
        Assert.Equal(150, _chat.Lines.Count);
        _chat.Shown(on: false);
    });

    [Theory]
    [InlineData(400, false)]
    [InlineData(600, true)]
    public void Loading_shows_only_when_it_takes_long(int milliseconds, bool shows) => UiPump.Run(async () =>
    {
        await Open();
        var late = new TaskCompletionSource<Result<MateMessagesView>>();
        _pages.Enqueue(late.Task);
        var loading = _chat.LoadOlder();

        _clock.Advance(TimeSpan.FromMilliseconds(milliseconds));
        await Pass();
        Assert.Equal(shows ? ChatWords.LoadingOlder : null, _chat.OlderNote);

        late.SetResult(Page(1, 100));
        await loading;
        Assert.Null(_chat.OlderNote);
        _chat.Shown(on: false);
    });

    [Fact]
    public void Nothing_is_asked_while_the_chat_is_not_seen() => UiPump.Run(async () =>
    {
        await Open();
        _chat.Shown(on: false);

        await _chat.LoadOlder();

        Assert.Empty(_asked);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_late_page_is_thrown_away(bool newConversation) => UiPump.Run(async () =>
    {
        await Open();
        var late = new TaskCompletionSource<Result<MateMessagesView>>();
        _pages.Enqueue(late.Task);
        var loading = _chat.LoadOlder();

        if (newConversation)
        {
            _view = new MateMessagesView("b", "idle", [Said(1)]);
            _clock.Advance(TimeSpan.FromSeconds(5));
            await Pass();
        }
        else
        {
            _chat.Shown(on: false);
        }

        late.SetResult(Page(51, 100, earlier: true, before: 51));
        await loading;

        Assert.DoesNotContain("message 51", Said(), StringComparer.Ordinal);
        Assert.Null(_chat.OlderNote);
        _chat.Shown(on: false);
    });

    // why: 'after' goes on from the newest message, and a text of yours that is on its way is not one of the old ones
    [Fact]
    public void A_page_leaves_new_messages_and_your_open_one_alone() => UiPump.Run(async () =>
    {
        await Open();
        _chat.Draft = "message 60";
        await _chat.Send.Run();
        var late = new TaskCompletionSource<Result<MateMessagesView>>();
        _pages.Enqueue(late.Task);
        var loading = _chat.LoadOlder();
        _view = new MateMessagesView("a", "idle", [Said(151)]);
        _clock.Advance(TimeSpan.FromSeconds(5));
        await Pass();

        late.SetResult(new MateMessagesView("a", "idle", [new(60, "you", KnownInstants.Epoch, "message 60")], Earlier: false));
        await loading;
        _view = new MateMessagesView("a", "idle", [Said(152)]);
        _clock.Advance(TimeSpan.FromSeconds(5));
        await Pass();

        Assert.Equal(["message 60", .. Numbers(101, 152), "message 60"], Said(), StringComparer.Ordinal);
        Assert.Contains("Sent", _chat.Lines.OfType<ChatBubble>().Last().Caption, StringComparison.Ordinal);
        _chat.Shown(on: false);
    });

    [Fact]
    public void The_phone_stops_at_500_and_says_where_the_rest_is() => UiPump.Run(async () =>
    {
        _view = Newest(571, 620);
        await Open();
        for (var from = 521; from > 100; from -= 50)
        {
            Answer(Page(from, from + 49, earlier: true, before: from));
        }

        for (var i = 0; i < 12; i++)
        {
            await _chat.LoadOlder();
        }

        Assert.Equal(9, _asked.Count);
        Assert.Equal(Numbers(121, 620), Said(), StringComparer.Ordinal);
        Assert.Equal(ChatWords.Older, _chat.Start);
        _chat.Shown(on: false);
    });

    private static MateMessageView Said(int seq) => new(seq, "mate", KnownInstants.Epoch, "message " + seq.ToString(CultureInfo.InvariantCulture));

    private static MateMessageView[] Messages(int from, int to) => [.. Enumerable.Range(from, Math.Max(0, to - from + 1)).Select(Said)];

    private static MateMessagesView Newest(int from, int to) => new("a", "idle", Messages(from, to), Earlier: true);

    private static MateMessagesView Page(int from, int to, bool earlier = false, long? before = null) => new("a", "idle", Messages(from, to), earlier, Before: before);

    private static IEnumerable<string> Numbers(int from, int to) => Messages(from, to).Select(static m => m.Text);

    private IEnumerable<string> Said() => _chat.Lines.OfType<ChatBubble>().Select(static b => b.Text);

    private void Answer(Result<MateMessagesView> page) => _pages.Enqueue(Task.FromResult(page));

    private async Task Open()
    {
        _chat.Shown(on: true);
        await Task.Yield();
    }

    private static async Task Pass()
    {
        for (var i = 0; i < 5; i++)
        {
            await Task.Yield();
        }
    }
}
