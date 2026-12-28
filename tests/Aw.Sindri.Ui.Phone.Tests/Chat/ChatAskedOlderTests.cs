using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Chat;

/// <summary>A read of older messages that a person asked for by a press is spoken once (issue 7023); one that a scroll started never is.</summary>
[Lane(TestLane.Unit)]
public sealed class ChatAskedOlderTests
{
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly Queue<Result<MateMessagesView>> _pages = [];
    private readonly List<string> _said = [];
    private readonly ChatTalk _chat;
    private int _newest = 150;

    public ChatAskedOlderTests()
    {
        _chat = new ChatTalk(
            (_, _, _) => Task.FromResult<Result<MateMessagesView>>(new MateMessagesView("a", "idle", [.. Numbered(101, _newest)], Earlier: true, Before: 101)),
            static (body, _) => Task.FromResult<Result<MateMessageResult>>(new MateMessageResult(body.Id, "delivered")),
            _clock, MateChatWords.Subject)
        {
            ReadOlder = (_, _, _) => Task.FromResult(_pages.Dequeue()),
            Announce = _said.Add,
        };
    }

    [Theory]
    [InlineData(81, "20 older messages loaded")]
    [InlineData(100, "1 older message loaded")]
    public void A_press_after_a_failure_says_how_many_came(int from, string words) => UiPump.Run(async () =>
    {
        await Failed();
        _pages.Enqueue(Page(from, 100, earlier: true));

        await _chat.LoadAsked();

        Assert.Equal([words], _said);
        _chat.Shown(on: false);
    });

    [Fact]
    public void The_last_page_is_said_by_its_number_too() => UiPump.Run(async () =>
    {
        await Failed();
        _pages.Enqueue(Page(71, 100, earlier: false));

        await _chat.LoadAsked();

        Assert.Equal(["30 older messages loaded"], _said);
        _chat.Shown(on: false);
    });

    [Fact]
    public void Nothing_left_is_said() => UiPump.Run(async () =>
    {
        await Failed();
        _pages.Enqueue(Page(1, 0, earlier: false));

        await _chat.LoadAsked();

        Assert.Equal([ChatWords.NoOlder], _said);
        _chat.Shown(on: false);
    });

    [Fact]
    public void A_place_that_is_gone_says_where_the_rest_is() => UiPump.Run(async () =>
    {
        await Failed();
        _pages.Enqueue(new Error("SND-MATE-014", ErrorKind.Conflict, "This place in the conversation can't be used"));

        await _chat.LoadAsked();

        Assert.Equal([ChatWords.Older], _said);
        _chat.Shown(on: false);
    });

    // why: the button comes back, and nothing else would tell that the press did anything
    [Fact]
    public void A_press_that_fails_again_is_said_and_a_later_scroll_is_not() => UiPump.Run(async () =>
    {
        await Failed();
        _pages.Enqueue(SindriUiErrors.Unreachable.With("the link dropped"));
        _pages.Enqueue(Page(81, 100, earlier: true));

        await _chat.LoadAsked();
        _chat.AllowOlder();
        await _chat.LoadOlder();

        Assert.Equal([ChatWords.OlderFailed], _said);
        Assert.Equal(70, _chat.Lines.Count);
        _chat.Shown(on: false);
    });

    [Fact]
    public void A_press_that_ends_after_ten_empty_pages_says_what_the_button_offers() => UiPump.Run(async () =>
    {
        await Failed();
        for (var before = 100; before > 90; before--)
        {
            _pages.Enqueue(new MateMessagesView("a", "idle", [], Earlier: true, Before: before));
        }

        await _chat.LoadAsked();

        Assert.Equal([ChatWords.OlderPaused], _said);
        _chat.Shown(on: false);
    });

    // why: live messages can fill the chat while the button of a failed read still stands
    [Fact]
    public void A_press_in_a_chat_that_has_filled_up_says_where_the_rest_is() => UiPump.Run(async () =>
    {
        await Failed();
        _newest = 600;
        _chat.Shown(on: false);
        _chat.Shown(on: true);
        await Task.Yield();

        await _chat.LoadAsked();

        Assert.Equal(500, _chat.Lines.Count);
        Assert.Equal([ChatWords.Older], _said);
        _chat.Shown(on: false);
    });

    private static IEnumerable<MateMessageView> Numbered(int from, int to) =>
        Enumerable.Range(from, Math.Max(0, to - from + 1)).Select(static i => new MateMessageView(i, "mate", KnownInstants.Epoch, "message " + i.ToString(CultureInfo.InvariantCulture)));

    private static Result<MateMessagesView> Page(int from, int to, bool earlier) => new MateMessagesView("a", "idle", [.. Numbered(from, to)], earlier, Before: earlier ? from : null);

    // the chat is up, and its read of older messages failed
    private async Task Failed()
    {
        _chat.Shown(on: true);
        await Task.Yield();
        _pages.Enqueue(SindriUiErrors.Unreachable.With("the link dropped"));
        await _chat.LoadOlder();
        Assert.True(_chat.HasOlderFailed);
    }
}
