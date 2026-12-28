using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.SessionPage;
using Aw.Sindri.Ui.Phone.Storage;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Chat;

/// <summary>A chat's typing is written late, and at once before a send, when the chat leaves the screen and when its page goes.</summary>
[Lane(TestLane.Unit)]
public sealed class ChatLateSaveTests
{
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly Recorded _kept = new();

    [Fact]
    public void Typing_is_written_half_a_second_later_and_only_once()
    {
        var chat = Talk(static () => { });

        chat.Draft = "p";
        chat.Draft = "push";
        Assert.Empty(_kept.Saved);
        _clock.Advance(TimeSpan.FromMilliseconds(500));

        Assert.Equal("push", Assert.Single(_kept.Saved).Draft);
    }

    [Fact]
    public void A_text_is_written_before_it_is_sent() => UiPump.Run(async () =>
    {
        IReadOnlyList<KeptChat> atSend = [];
        var chat = Talk(() => atSend = [.. _kept.Saved]);
        chat.Shown(on: true);
        chat.Draft = "push it";

        await chat.Send.Run();

        Assert.Equal("push it", Assert.Single(atSend[^1].Messages).Text);
        chat.Shown(on: false);
    });

    [Fact]
    public void A_chat_that_leaves_the_screen_writes_what_waits() => UiPump.Run(() =>
    {
        var chat = Talk(static () => { });
        chat.Shown(on: true);
        chat.Draft = "half";

        chat.Shown(on: false);

        Assert.Equal("half", _kept.Saved[^1].Draft);
        return Task.CompletedTask;
    });

    // why: a page whose link is down tells its chat after every key that it is not on the screen
    [Fact]
    public void A_chat_that_is_not_reading_writes_no_key_at_once()
    {
        var chat = Talk(static () => { });

        chat.Draft = "h";
        chat.Shown(on: false);
        chat.Draft = "ha";
        chat.Shown(on: false);

        Assert.Empty(_kept.Saved);
    }

    [Fact]
    public void A_page_that_goes_writes_what_waits()
    {
        var chat = Talk(static () => { });
        chat.Draft = "half";

        chat.LetGo();

        Assert.Equal("half", Assert.Single(_kept.Saved).Draft);
    }

    private ChatTalk Talk(Action sent)
    {
        var chat = new ChatTalk(
            static (_, _, _) => Task.FromResult<Result<MateMessagesView>>(new MateMessagesView("a", "idle", [])),
            (_, _) =>
            {
                sent();
                return Task.FromResult<Result<MateMessageResult>>(new MateMessageResult("id-1", "delivered"));
            },
            _clock,
            SessionWords.Subject);
        chat.Remember(new LateChatMemory(_kept, "studio/s1", new LateWrites(_clock)));
        return chat;
    }

    private sealed class Recorded : IChatMemory
    {
        internal List<KeptChat> Saved { get; } = [];

        public KeptChat? Load() => null;

        public void Save(KeptChat chat) => Saved.Add(chat);
    }
}
