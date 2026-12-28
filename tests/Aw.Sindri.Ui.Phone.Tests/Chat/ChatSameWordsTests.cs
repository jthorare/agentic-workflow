using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Chat;

/// <summary>Two sends can have the same words (issue 7040): one line of the transcript never takes away the one that may be lost.</summary>
[Lane(TestLane.Unit)]
public sealed class ChatSameWordsTests : IChatMemory
{
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly Queue<Func<ChatTalk, Result<MateMessageResult>>> _answers = new();
    private MateMessagesView _view = new("a", "idle", [new(1, "mate", KnownInstants.Epoch, "Ready.")]);
    private KeptChat? _kept;
    private bool _unreadable;
    private TaskCompletionSource<Result<MateMessageResult>>? _held;

    public KeptChat? Load() => _kept;

    public void Save(KeptChat chat) => _kept = chat;

    [Fact]
    public void After_a_restart_the_line_settles_the_delivered_one_and_not_the_lost_one() => UiPump.Run(async () =>
    {
        var before = Open();
        await Say(before, Delivered);
        await Say(before, Lost);
        before.Shown(on: false);
        Arrives(2);

        var after = Open();

        var open = Assert.Single(_kept!.Messages);
        Assert.True(open.CanRetry);
        Assert.Equal(2, Yours(after).Count);
        _ = Assert.Single(Yours(after), static b => b.IsDoubtful);
        after.Shown(on: false);
    });

    [Fact]
    public void A_delivered_one_stays_delivered_after_a_restart() => UiPump.Run(async () =>
    {
        var before = Open();
        await Say(before, Delivered);
        before.Shown(on: false);

        var after = Open();

        var mine = Assert.Single(Yours(after));
        Assert.False(mine.IsDoubtful);
        Assert.False(mine.CanRetry);
        Assert.EndsWith(ChatWords.Sent, mine.Caption, StringComparison.Ordinal);
        after.Shown(on: false);
    });

    [Fact]
    public void With_the_page_open_the_line_settles_the_delivered_one_and_not_the_lost_one() => UiPump.Run(async () =>
    {
        var chat = Open();
        await Say(chat, Lost);
        await Say(chat, Delivered);
        Arrives(2);

        ReadAgain(chat);

        var open = Assert.Single(_kept!.Messages);
        Assert.True(open.CanRetry);
        _ = Assert.Single(Yours(chat), static b => b.IsDoubtful);
        chat.Shown(on: false);
    });

    [Fact]
    public void The_same_words_typed_in_the_terminal_never_settle_a_refused_one() => UiPump.Run(async () =>
    {
        var chat = Open();
        await Say(chat, Refused);
        Arrives(2);

        ReadAgain(chat);

        Assert.Equal(2, Yours(chat).Count);
        var open = Assert.Single(_kept!.Messages);
        Assert.Null(open.Id);
        chat.Shown(on: false);
    });

    [Fact]
    public void In_an_empty_chat_a_line_at_the_first_place_settles_it() => UiPump.Run(async () =>
    {
        _view = _view with { Messages = [] };
        var chat = Open();
        await Say(chat, Lost);
        Arrives(0);

        ReadAgain(chat);

        var mine = Assert.Single(Yours(chat));
        Assert.False(mine.IsDoubtful);
        chat.Shown(on: false);
    });

    // why: the read that shows the line may be the first send's, and the second one isn't known as delivered yet
    [Fact]
    public void A_line_read_while_the_second_send_is_open_leaves_the_lost_one() => UiPump.Run(async () =>
    {
        var chat = Open();
        await Say(chat, Lost);
        _held = new TaskCompletionSource<Result<MateMessageResult>>();
        chat.Draft = "go on";
        var sending = chat.Send.Run();
        Arrives(2);
        await Pass(5);
        _held.SetResult(new MateMessageResult("x", "delivered"));
        await sending;

        var open = Assert.Single(_kept!.Messages);
        Assert.True(open.CanRetry);
        Assert.Equal(2, Yours(chat).Count);
        _ = Assert.Single(Yours(chat), static b => b.IsDoubtful);
        chat.Shown(on: false);
    });

    [Fact]
    public void A_delivered_one_without_its_line_can_be_taken_away_after_a_minute() => UiPump.Run(async () =>
    {
        var chat = Open();
        await Say(chat, Delivered);
        await Pass(30);
        Assert.False(Yours(chat)[0].CanDismiss);

        await Pass(35);
        Assert.True(Yours(chat)[0].CanDismiss);
        await Yours(chat)[0].Dismiss.Run();

        Assert.Empty(Yours(chat));
        Assert.Empty(_kept?.Messages ?? []);
        chat.Shown(on: false);
    });

    [Theory]
    [InlineData(true, 23, 1)]
    [InlineData(true, 25, 0)]
    [InlineData(false, 25, 1)]
    public void Only_a_delivered_one_is_let_go_after_a_day(bool delivered, int hours, int loaded) => UiPump.Run(async () =>
    {
        var before = Open();
        await Say(before, delivered ? Delivered : Lost);
        before.Shown(on: false);
        _clock.Advance(TimeSpan.FromHours(hours));

        var after = Open();

        Assert.Equal(loaded, Yours(after).Count);
        after.Shown(on: false);
    });

    [Fact]
    public void A_refused_one_keeps_its_retry_when_a_new_conversation_starts() => UiPump.Run(async () =>
    {
        var chat = Open();
        await Say(chat, Refused);

        _view = new("b", "idle", [new(1, "mate", KnownInstants.Epoch, "Hello.")]);
        ReadAgain(chat);

        var mine = Assert.IsType<ChatBubble>(chat.Lines[^1]);
        Assert.True(mine is { CanRetry: true, IsRefused: true, IsDoubtful: false });
        var open = Assert.Single(_kept!.Messages);
        Assert.Null(open.Id);
        chat.Shown(on: false);
    });

    [Fact]
    public void A_retry_of_a_refused_one_is_not_settled_by_a_line_from_before_it() => UiPump.Run(async () =>
    {
        var chat = Open();
        await Say(chat, Refused);
        Arrives(2);
        ReadAgain(chat);
        _answers.Enqueue(Lost);
        await Yours(chat)[^1].Retry.Run();
        chat.Shown(on: false);

        // why: after a restart the newest page brings the older line again
        var after = Open();

        var open = Assert.Single(_kept!.Messages);
        Assert.True(open.CanRetry);
        after.Shown(on: false);
    });

    // why: let go before the line is read, the lost one would be the only one left for it
    [Fact]
    public void A_day_later_the_line_still_goes_to_the_delivered_one_and_not_the_lost_one() => UiPump.Run(async () =>
    {
        var before = Open();
        await Say(before, Delivered);
        await Say(before, Lost);
        before.Shown(on: false);
        _clock.Advance(TimeSpan.FromHours(25));
        Arrives(2);

        var after = Open();

        var open = Assert.Single(_kept!.Messages);
        Assert.True(open.CanRetry);
        Assert.Equal(2, Yours(after).Count);
        _ = Assert.Single(Yours(after), static b => b.IsDoubtful);
        after.Shown(on: false);
    });

    [Fact]
    public void A_day_old_delivered_one_stays_until_a_read_answers() => UiPump.Run(async () =>
    {
        var before = Open();
        await Say(before, Delivered);
        before.Shown(on: false);
        _clock.Advance(TimeSpan.FromHours(25));
        _unreadable = true;

        var after = Open();
        _ = Assert.Single(Yours(after));

        _unreadable = false;
        ReadAgain(after);

        Assert.Empty(Yours(after));
        after.Shown(on: false);
    });

    [Fact]
    public void A_send_that_throws_leaves_a_doubted_message_and_reading_goes_on() => UiPump.Run(async () =>
    {
        var chat = Open();
        await Say(chat, static _ => throw new InvalidOperationException("broke"));

        var mine = Assert.Single(Yours(chat));
        Assert.True(mine is { IsDoubtful: true, CanRetry: true });

        Arrives(2);
        await Pass(5);

        Assert.False(Assert.Single(Yours(chat)).IsDoubtful);
        chat.Shown(on: false);
    });

    private static Result<MateMessageResult> Delivered(ChatTalk chat) => new MateMessageResult("x", "delivered");

    private static Result<MateMessageResult> Lost(ChatTalk chat) => SindriUiErrors.Unreachable.With("the link dropped");

    // why: with other text in the box, the refused message stays as a line with its own retry
    private static Result<MateMessageResult> Refused(ChatTalk talk)
    {
        talk.Draft = "next";
        return new Error("SND-CHAT-005", ErrorKind.Conflict, "refused");
    }

    private static List<ChatBubble> Yours(ChatTalk chat) => [.. chat.Lines.OfType<ChatBubble>().Where(static b => b.IsYours)];

    private static void ReadAgain(ChatTalk chat)
    {
        chat.Shown(on: false);
        chat.Shown(on: true);
    }

    private void Arrives(long seq) => _view = _view with { Messages = [.. _view.Messages, new(seq, "you", KnownInstants.Epoch, "go on")] };

    private async Task Say(ChatTalk chat, Func<ChatTalk, Result<MateMessageResult>> answer)
    {
        _answers.Enqueue(answer);
        chat.Draft = "go on";
        await chat.Send.Run();
    }

    private async Task Pass(int seconds)
    {
        _clock.Advance(TimeSpan.FromSeconds(seconds));
        for (var i = 0; i < 5; i++)
        {
            await Task.Yield();
        }
    }

    private ChatTalk Open()
    {
        ChatTalk? chat = null;
        chat = new ChatTalk(
            (after, _, _) => Task.FromResult<Result<MateMessagesView>>(
                _unreadable ? SindriUiErrors.Unreachable.With("the link dropped") : _view with { Messages = [.. _view.Messages.Where(m => after is null || m.Seq > after)] }),
            (_, _) => _held?.Task ?? Task.FromResult(_answers.Dequeue()(chat!)),
            _clock,
            MateChatWords.Subject);
        chat.Remember(this);
        chat.Shown(on: true);
        return chat;
    }
}
