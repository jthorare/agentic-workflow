using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Chat;

/// <summary>
/// The phone's clock and the computer's differ (issue 7040): a sent message is still found in the transcript once, and the same words from before it are
/// never taken for it. The computer says <see cref="KnownInstants.Epoch"/>; the phone is some minutes off.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class ChatClockTests : IChatMemory
{
    private MateMessagesView _view = new("a", "idle", [new(1, "mate", KnownInstants.Epoch.AddMinutes(-2), "Ready.")]);
    private MateMessagesView _older = new("a", "idle", []);
    private KeptChat? _kept;
    private bool _lost = true;

    public KeptChat? Load() => _kept;

    public void Save(KeptChat chat) => _kept = chat;

    [Theory]
    [InlineData(-5)]
    [InlineData(0)]
    [InlineData(5)]
    public void A_kept_message_that_arrived_shows_once_after_a_restart(int phoneMinutesAhead) => UiPump.Run(async () =>
    {
        var before = Open(phoneMinutesAhead);
        await Say(before, "go on");
        before.Shown(on: false);
        _view = _view with { Messages = [.. _view.Messages, new(2, "you", KnownInstants.Epoch, "go on")] };

        var after = Open(phoneMinutesAhead);
        await Task.Yield();

        var mine = Assert.Single(Yours(after));
        Assert.False(mine.CanRetry);
        Assert.False(mine.IsDoubtful);
        Assert.Empty(_kept?.Messages ?? []);
        after.Shown(on: false);
    });

    [Theory]
    [InlineData(-5)]
    [InlineData(0)]
    [InlineData(5)]
    public void The_same_words_from_before_do_not_settle_a_kept_message(int phoneMinutesAhead) => UiPump.Run(async () =>
    {
        _view = _view with { Messages = [new(1, "you", KnownInstants.Epoch.AddMinutes(-1), "go on")] };
        var before = Open(phoneMinutesAhead);
        await Say(before, "go on");
        before.Shown(on: false);

        var after = Open(phoneMinutesAhead);
        await Task.Yield();

        Assert.True(Yours(after)[^1].IsDoubtful);
        _ = Assert.Single(_kept?.Messages ?? []);
        after.Shown(on: false);
    });

    // why: after a long time away, the newest page starts past the message, and only an older page holds it
    [Theory]
    [InlineData(-5, true)]
    [InlineData(5, true)]
    [InlineData(-5, false)]
    [InlineData(5, false)]
    public void An_older_page_settles_it_only_with_a_message_from_after_the_try(int phoneMinutesAhead, bool fromAfter) => UiPump.Run(async () =>
    {
        _view = _view with { Messages = [new(2, "mate", KnownInstants.Epoch.AddMinutes(-2), "Ready.")] };
        var before = Open(phoneMinutesAhead);
        await Say(before, "go on");
        before.Shown(on: false);
        _view = _view with { Messages = [new(9, "mate", KnownInstants.Epoch, "Done.")], Earlier = true };
        _older = new("a", "idle", [new(fromAfter ? 3 : 1, "you", KnownInstants.Epoch.AddMinutes(fromAfter ? 0 : -3), "go on")]);

        var after = Open(phoneMinutesAhead);
        await after.LoadOlder();

        Assert.Equal(!fromAfter, Yours(after).Exists(static b => b.IsDoubtful));
        Assert.Equal(fromAfter ? 1 : 2, Yours(after).Count);
        after.Shown(on: false);
    });

    // why: the order comes from the computer's places, so the phone's clock can't turn it around
    [Theory]
    [InlineData(-5)]
    [InlineData(5)]
    public void Sent_messages_keep_their_order_and_show_once(int phoneMinutesAhead) => UiPump.Run(async () =>
    {
        _lost = false;
        var chat = Open(phoneMinutesAhead);
        await Say(chat, "one");
        await Say(chat, "two");
        _view = _view with { Messages = [.. _view.Messages, new(2, "you", KnownInstants.Epoch, "one"), new(3, "mate", KnownInstants.Epoch, "Ok."), new(4, "you", KnownInstants.Epoch, "two")] };
        chat.Shown(on: false);
        chat.Shown(on: true);
        await Task.Yield();

        Assert.Equal(["Ready.", "one", "Ok.", "two"], chat.Lines.OfType<ChatBubble>().Select(static b => b.Text));
        chat.Shown(on: false);
    });

    private static List<ChatBubble> Yours(ChatTalk chat) => [.. chat.Lines.OfType<ChatBubble>().Where(static b => b.IsYours && string.Equals(b.Text, "go on", StringComparison.Ordinal))];

    private static async Task Say(ChatTalk chat, string text)
    {
        chat.Draft = text;
        await chat.Send.Run();
    }

    // A chat as the app builds it, on a phone whose clock is off.
    private ChatTalk Open(int phoneMinutesAhead)
    {
        var clock = new FakeTimeProvider(KnownInstants.Epoch.AddMinutes(phoneMinutesAhead));
        var chat = new ChatTalk(
            (after, _, _) => Task.FromResult<Result<MateMessagesView>>(_view with { Messages = [.. _view.Messages.Where(m => after is null || m.Seq > after)] }),
            (body, _) => Task.FromResult<Result<MateMessageResult>>(_lost ? SindriUiErrors.Unreachable.With("the link dropped") : new MateMessageResult(body.Id, "delivered")),
            clock,
            MateChatWords.Subject)
        {
            ReadOlder = (_, _, _) => Task.FromResult<Result<MateMessagesView>>(_older),
        };
        chat.Remember(this);
        chat.Shown(on: true);
        return chat;
    }
}
