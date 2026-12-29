using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Mate;

/// <summary>The chat with the Mate (issue 5668): what it shows, how often it reads, and that a text is never sent twice by itself.</summary>
[Lane(TestLane.Unit)]
public sealed class MateChatTests
{
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly List<(long? After, string? Conversation)> _reads = [];
    private readonly List<MateMessageBody> _sent = [];
    private readonly ChatTalk _chat;
    private Result<MateMessagesView> _view = View("a");
    private Func<MateMessageBody, Task<Result<MateMessageResult>>> _answer = static b => Task.FromResult<Result<MateMessageResult>>(new MateMessageResult(b.Id, "delivered"));

    public MateChatTests()
    {
        _chat = new ChatTalk(
            (after, conversation, _) =>
            {
                _reads.Add((after, conversation));
                return Task.FromResult(_view);
            },
            (body, _) =>
            {
                _sent.Add(body);
                return _answer(body);
            },
            _clock, MateChatWords.Subject);
    }

    [Fact]
    public void A_Sindri_too_old_for_the_chat_asks_for_an_update() => UiPump.Run(async () =>
    {
        _view = new Error("SND-AUTH-002", ErrorKind.Forbidden, "made-up detail");

        await Open();

        Assert.Equal("Update Sindri on the computer to chat from here.", _chat.Status);
        _chat.Shown(on: false);
    });

    [Fact]
    public void It_shows_both_sides_and_asks_only_for_what_is_new() => UiPump.Run(async () =>
    {
        _view = View("a", You(1, "what is blocked?"), Mate(2, "Two things."));
        _chat.Shown(on: true);
        _view = View("a", Mate(3, "And one more."));
        await Pass(5);

        Assert.Equal(["you: what is blocked?", "mate: Two things.", "mate: And one more."], Said(), StringComparer.Ordinal);
        Assert.Equal([(null, null), (2L, "a")], _reads);
        _chat.Shown(on: false);
    });

    [Theory]
    [InlineData("idle", 5)]
    [InlineData("working", 1)]
    public void It_reads_every_second_only_while_the_mate_works_and_never_unseen(string state, int seconds) => UiPump.Run(async () =>
    {
        _view = View("a") with { State = state };
        _chat.Shown(on: true);
        for (var i = 1; i < 5 * seconds; i++)
        {
            await Pass(1);
        }

        Assert.Equal(5, _reads.Count);
        Assert.Equal(string.Equals(state, "working", StringComparison.Ordinal), _chat.IsWorking);
        _chat.Shown(on: false);
        await Pass(60);
        Assert.Equal(5, _reads.Count);
    });

    [Fact]
    public void A_sent_text_shows_at_once_and_becomes_the_transcripts_message() => UiPump.Run(async () =>
    {
        await Open();
        await Say("push it");

        Assert.Equal(["you: push it"], Said(), StringComparer.Ordinal);
        Assert.EndsWith("Sent", Bubble().Caption, StringComparison.Ordinal);
        Assert.Equal(("push it", "a", string.Empty), (_sent[0].Text, _sent[0].Conversation, _chat.Draft));
        Assert.Equal('7', _sent[0].Id[14]);   // why: Sindri tells an old id from a new one by the time in it

        _view = View("a", Mate(1, "One moment."), You(2, "push it"), Mate(3, "Done."));
        await Pass(1);

        Assert.Equal(["mate: One moment.", "you: push it", "mate: Done."], Said(), StringComparer.Ordinal);
        Assert.DoesNotContain("Sent", Said(1).Caption, StringComparison.Ordinal);
        _chat.Shown(on: false);
    });

    [Fact]
    public void A_lost_answer_is_not_sent_again_by_itself_and_a_tap_uses_the_same_id() => UiPump.Run(async () =>
    {
        await Open();
        _answer = static _ => Task.FromResult<Result<MateMessageResult>>(SindriUiErrors.Unreachable.With("the link dropped"));
        await Say("push it");
        await Pass(30);

        _ = Assert.Single(_sent);
        Assert.EndsWith(MateChatWords.Lost, Bubble().Caption, StringComparison.Ordinal);
        Assert.True(Bubble().CanRetry);

        _answer = static b => Task.FromResult<Result<MateMessageResult>>(new MateMessageResult(b.Id, "delivered"));
        await Bubble().Retry.Run();

        Assert.Equal(_sent[0], _sent[1]);
        Assert.False(Bubble().CanRetry);
        _chat.Shown(on: false);
    });

    // why: Sindri never types an uncertain one again, so a tap could do nothing
    [Fact]
    public void An_uncertain_one_points_at_the_terminal() => UiPump.Run(async () =>
    {
        await Open();
        _answer = static b => Task.FromResult<Result<MateMessageResult>>(new MateMessageResult(b.Id, "uncertain"));
        await Say("push it");

        Assert.EndsWith(MateChatWords.LookThere, Bubble().Caption, StringComparison.Ordinal);
        Assert.Equal((false, true), (Bubble().CanRetry, Bubble().CanDismiss));
        _chat.Shown(on: false);
    });

    [Fact]
    public void A_refused_text_goes_back_into_the_box_with_the_reason() => UiPump.Run(async () =>
    {
        await Open();
        _answer = static _ => Task.FromResult<Result<MateMessageResult>>(new Error("SND-MATE-011", ErrorKind.Conflict, "The Mate is asking a question"));
        await Say("push it");

        Assert.Empty(_chat.Lines);
        Assert.Equal("push it", _chat.Draft);
        Assert.Contains("asking a question", _chat.Note, StringComparison.Ordinal);
        _chat.Shown(on: false);
    });

    // why: the refusal says that this try typed nothing, and nothing about the first one
    [Theory]
    [InlineData("SND-MATE-013")]
    [InlineData("SND-REMOTE-009")]
    [InlineData("SND-REMOTE-001")]
    [InlineData("SND-AUTH-002")]
    public void A_refused_retry_of_a_lost_text_keeps_its_id(string code) => UiPump.Run(async () =>
    {
        await Open();
        _answer = static _ => Task.FromResult<Result<MateMessageResult>>(SindriUiErrors.Unreachable.With("the link dropped"));
        await Say("push it");
        _answer = _ => Task.FromResult<Result<MateMessageResult>>(new Error(code, ErrorKind.Conflict, "refused this time"));

        await Bubble().Retry.Run();

        Assert.Equal((string.Empty, true), (_chat.Draft, Bubble().CanRetry));
        Assert.EndsWith(MateChatWords.Lost, Bubble().Caption, StringComparison.Ordinal);
        Assert.Contains("refused this time", _chat.Note, StringComparison.Ordinal);
        await Bubble().Retry.Run();
        Assert.Equal([_sent[0].Id, _sent[0].Id, _sent[0].Id], _sent.Select(static b => b.Id), StringComparer.Ordinal);
        _chat.Shown(on: false);
    });

    // why: a new id would type the text a second time
    [Fact]
    public void A_retry_with_an_id_the_mate_no_longer_takes_is_given_up() => UiPump.Run(async () =>
    {
        await Open();
        _answer = static _ => Task.FromResult<Result<MateMessageResult>>(SindriUiErrors.Unreachable.With("the link dropped"));
        await Say("push it");
        _answer = static _ => Task.FromResult<Result<MateMessageResult>>(new Error("SND-MATE-012", ErrorKind.Conflict, "This message id can't be used"));

        await Bubble().Retry.Run();

        Assert.EndsWith(MateChatWords.LookThere, Bubble().Caption, StringComparison.Ordinal);
        Assert.Equal((string.Empty, false, true), (_chat.Draft, Bubble().CanRetry, Bubble().CanDismiss));
        _chat.Shown(on: false);
    });

    [Fact]
    public void A_refused_text_doesnt_replace_what_was_typed_since() => UiPump.Run(async () =>
    {
        await Open();
        var late = new TaskCompletionSource<Result<MateMessageResult>>();
        _answer = _ => late.Task;
        _chat.Draft = "push it";
        var sending = _chat.Send.Run();
        _chat.Draft = "another";
        late.SetResult(new Error("SND-MATE-011", ErrorKind.Conflict, "The Mate is asking a question"));
        await sending;

        Assert.Equal(("another", true), (_chat.Draft, Bubble().CanRetry));
        await Bubble().Retry.Run();
        Assert.NotEqual(_sent[0].Id, _sent[1].Id, StringComparer.Ordinal);
        _chat.Shown(on: false);
    });

    [Fact]
    public void While_the_mate_asks_nothing_is_sent_and_the_text_stays() => UiPump.Run(async () =>
    {
        await Open();
        _chat.Draft = "2";
        _view = View("a") with { State = "asking" };
        await Pass(5);
        await _chat.Send.Run();

        Assert.True(_chat.IsAsking);
        Assert.False(_chat.CanSend);
        Assert.Equal("2", _chat.Draft);
        Assert.Empty(_sent);
        _chat.Shown(on: false);
    });

    [Fact]
    public void A_new_conversation_gets_a_divider_and_a_text_typed_before_needs_a_second_tap() => UiPump.Run(async () =>
    {
        _view = View("a", Mate(9, "Bye."));
        await Open();
        _answer = static _ => Task.FromResult<Result<MateMessageResult>>(SindriUiErrors.Unreachable.With("the link dropped"));
        await Say("one");
        _chat.Draft = "two";
        _view = View("b", Mate(1, "Hello."));
        await Pass(1);

        Assert.Equal(["mate: Bye.", "you: one", ChatWords.NewConversation, "mate: Hello."], Said(), StringComparer.Ordinal);
        Assert.False(Said(1).CanRetry);
        await _chat.Send.Run();
        Assert.Equal((MateChatWords.TapAgain, 1), (_chat.Note, _sent.Count));
        await _chat.Send.Run();
        Assert.Equal(("two", "b"), (_sent[1].Text, _sent[1].Conversation));
        _chat.Shown(on: false);
    });

    [Fact]
    public void Without_a_chat_it_waits_twenty_seconds_before_it_says_so() => UiPump.Run(async () =>
    {
        _view = new MateMessagesView(Conversation: null, "unknown", []);
        await Open();

        Assert.Equal((MateChatWords.Waiting, false), (_chat.Status, _chat.HasChat));
        await Pass(10);
        Assert.Equal(MateChatWords.Waiting, _chat.Status);
        await Pass(15);
        Assert.Equal(MateChatWords.NoChat, _chat.Status);
        _chat.Shown(on: false);
    });

    [Fact]
    public void A_failed_read_says_why_and_keeps_the_messages() => UiPump.Run(async () =>
    {
        _view = View("a", Mate(1, "Hello."));
        await Open();
        _view = SindriUiErrors.Unreachable.With("the link dropped");
        await Pass(5);

        Assert.Equal(["mate: Hello."], Said(), StringComparer.Ordinal);
        Assert.NotNull(_chat.Status);
        _view = View("a");
        await Pass(5);
        Assert.Null(_chat.Status);
        _chat.Shown(on: false);
    });

    [Fact]
    public void A_stopped_mate_keeps_the_text_and_takes_none() => UiPump.Run(async () =>
    {
        await Open();
        _chat.Draft = "push it";
        Assert.True(_chat.CanSend);

        _chat.IsOff = true;
        await _chat.Send.Run();

        Assert.False(_chat.CanSend);
        Assert.Equal(("push it", 0), (_chat.Draft, _sent.Count));
        _chat.Shown(on: false);
    });

    [Fact]
    public void A_pasted_text_is_sent_as_one_line() => UiPump.Run(async () =>
    {
        await Open();
        await Say("one\r\ntwo\tthree\u2028four ");

        Assert.Equal("one two three four", _sent[0].Text);
        _chat.Shown(on: false);
    });

    [Fact]
    public void Only_https_pages_and_addresses_of_the_computer_become_links()
    {
        var links = TextLinks.LinksIn("See https://example.com/a?b=1. Not http://example.com, javascript:alert(1), https://you@example.com/x or file:///etc");

        Assert.Equal(["https://example.com/a?b=1", "file:///etc"], links.Select(static l => l.Address.AbsoluteUri), StringComparer.Ordinal);
    }

    private static MateMessagesView View(string conversation, params MateMessageView[] messages) => new(conversation, "idle", messages);

    private static MateMessageView You(long seq, string text) => new(seq, "you", KnownInstants.Epoch, text);

    private static MateMessageView Mate(long seq, string text) => new(seq, "mate", KnownInstants.Epoch, text);

    private async Task Open()
    {
        _chat.Shown(on: true);
        await Task.Yield();
    }

    private Task Say(string text)
    {
        _chat.Draft = text;
        return _chat.Send.Run();
    }

    // Lets the time go by, then lets what waited for it run.
    private async Task Pass(int seconds)
    {
        _clock.Advance(TimeSpan.FromSeconds(seconds));
        for (var i = 0; i < 5; i++)
        {
            await Task.Yield();
        }
    }

    private ChatBubble Bubble() => Assert.Single(_chat.Lines.OfType<ChatBubble>());

    private ChatBubble Said(int at) => Assert.IsType<ChatBubble>(_chat.Lines[at]);

    private IEnumerable<string> Said() => _chat.Lines.Select(static l => l switch
    {
        ChatBubble bubble => (bubble.IsYours ? "you: " : "mate: ") + bubble.Text,
        ChatDivider divider => divider.Text,
        _ => "?",
    });
}
