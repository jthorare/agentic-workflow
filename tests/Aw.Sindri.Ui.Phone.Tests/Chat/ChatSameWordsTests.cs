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
        await Say(chat, static talk =>
        {
            // why: with other text in the box, the refused message stays as a line with its own retry
            talk.Draft = "next";
            return new Error("SND-CHAT-005", ErrorKind.Conflict, "refused");
        });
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

    private static Result<MateMessageResult> Delivered(ChatTalk chat) => new MateMessageResult("x", "delivered");

    private static Result<MateMessageResult> Lost(ChatTalk chat) => SindriUiErrors.Unreachable.With("the link dropped");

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

    private ChatTalk Open()
    {
        ChatTalk? chat = null;
        chat = new ChatTalk(
            (after, _, _) => Task.FromResult<Result<MateMessagesView>>(_view with { Messages = [.. _view.Messages.Where(m => after is null || m.Seq > after)] }),
            (_, _) => Task.FromResult(_answers.Dequeue()(chat!)),
            _clock,
            MateChatWords.Subject);
        chat.Remember(this);
        chat.Shown(on: true);
        return chat;
    }
}
