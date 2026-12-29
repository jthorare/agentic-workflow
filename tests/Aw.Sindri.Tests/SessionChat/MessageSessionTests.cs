using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.SessionChat;

/// <summary>A message to a session is typed at most once (issue 7040).</summary>
[Lane(TestLane.Unit)]
public sealed class MessageSessionTests
{
    private readonly SessionChatWorld _world = new();

    [Theory]
    [InlineData(MateSend.Delivered, "delivered")]
    [InlineData(MateSend.Sent, "sent")]
    [InlineData(MateSend.Uncertain, "uncertain")]
    public async Task The_same_id_is_typed_once_and_answers_the_same_again(MateSend send, string outcome)
    {
        _world.Typing.Answer = send;

        var first = await _world.Send(1, "hello");
        var again = await _world.Send(1, "hello");

        Assert.Equal((outcome, outcome), (first.Value.Outcome, again.Value.Outcome));
        Assert.Equal([(SessionChatWorld.Tmux, "hello")], _world.Typing.Typed);
    }

    [Fact]
    public async Task A_repeat_after_the_session_ended_answers_the_same()
    {
        _ = await _world.Send(1, "hello");
        _world.End(SessionChatWorld.InTmux());

        Assert.Equal("delivered", (await _world.Send(1, "hello")).Value.Outcome);
        _ = Assert.Single(_world.Typing.Typed);
    }

    [Fact]
    public async Task The_same_id_for_another_text_or_session_is_refused()
    {
        _ = await _world.Send(1, "hello");
        _world.Observe(SessionChatWorld.InTmux(), SessionChatWorld.InTmux(SessionChatWorld.Other, pid: 2, tmux: "sindri-other"));

        var text = await _world.Send(1, "bye");
        var session = await _world.Send(1, "hello", SessionChatWorld.Conversation(SessionChatWorld.Other, pid: 2), SessionChatWorld.Ref(SessionChatWorld.Other));

        Assert.Equal((SindriErrors.SessionMessageRefused.Code, SindriErrors.SessionMessageRefused.Code), (text.Error.Code, session.Error.Code));
        _ = Assert.Single(_world.Typing.Typed);
    }

    [Fact]
    public async Task Two_calls_at_once_with_one_id_type_once()
    {
        var answers = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(async () => await _world.Send(1, "hello"), TestContext.Current.CancellationToken)));

        Assert.All(answers, static a => Assert.Equal("delivered", a.Value.Outcome));
        _ = Assert.Single(_world.Typing.Typed);
    }

    [Fact]
    public async Task The_receipt_is_saved_before_anything_is_typed()
    {
        MateReceipt? seen = null;
        _world.Typing.Before = () => seen = Assert.Single(_world.Receipts.Saved.Kept);

        _ = await _world.Send(1, "hello");

        Assert.NotNull(seen);
        Assert.Null(seen.Outcome);
    }

    // why: Sindri stopped while it typed, so nobody knows what arrived
    [Fact]
    public async Task A_repeat_of_a_message_whose_typing_never_ended_is_uncertain()
    {
        var open = MateReceipts.None;
        _world.Typing.Before = () => open = _world.Receipts.Saved;
        _ = await _world.Send(1, "hello");
        _ = _world.Receipts.Save(open);

        Assert.Equal("uncertain", (await _world.Send(1, "hello")).Value.Outcome);
        _ = Assert.Single(_world.Typing.Typed);
    }

    // why: the receipt of an id this old may be gone, so it could have been typed already
    [Fact]
    public async Task An_id_older_than_every_receipt_kept_is_not_typed()
    {
        _ = _world.Receipts.Save(new MateReceipts([], MateMessageId.From(SessionChatWorld.Id(5))));

        Assert.Equal(SindriErrors.SessionMessageRefused.Code, (await _world.Send(4, "hello")).Error.Code);
        Assert.Empty(_world.Typing.Typed);
    }

    [Fact]
    public async Task A_screen_that_cant_be_read_is_said_so_and_the_id_stays_free()
    {
        _world.Typing.Answer = MateSend.Unreadable;

        var refused = await _world.Send(1, "hello");
        _world.Typing.Answer = MateSend.Delivered;

        Assert.Equal(SindriErrors.SessionScreenUnreadable.Code, refused.Error.Code);
        Assert.Equal("delivered", (await _world.Send(1, "hello")).Value.Outcome);
    }

    [Theory]
    [InlineData(MateSend.Draft, "SND-CHAT-008", "A draft stands in the agent's input box")]
    [InlineData(MateSend.NoLetters, "SND-CHAT-009", "vim keys")]
    public async Task What_stands_in_the_prompt_is_said_and_the_id_stays_free(MateSend outcome, string code, string said)
    {
        _world.Typing.Answer = outcome;

        var refused = await _world.Send(1, "hello");
        _world.Typing.Answer = MateSend.Delivered;

        Assert.Equal(code, refused.Error.Code);
        Assert.Contains(said, refused.Error.Message, StringComparison.Ordinal);
        Assert.Equal("delivered", (await _world.Send(1, "hello")).Value.Outcome);
    }

    [Theory]
    [InlineData("default")]
    [InlineData("team")]
    public async Task Nothing_is_typed_into_a_terminal_that_isnt_sindris(string socket)
    {
        _world.Observe(SessionChatWorld.InTmux(socket: socket));

        Assert.Equal(SindriErrors.SessionCannotSend.Code, (await _world.Send(1, "hello")).Error.Code);
        Assert.Empty(_world.Typing.Typed);
        Assert.Empty(_world.Receipts.Saved.Kept);
    }

    [Fact]
    public async Task Nothing_is_typed_into_an_ended_session()
    {
        _world.End(SessionChatWorld.InTmux());

        Assert.Equal(SindriErrors.SessionCannotSend.Code, (await _world.Send(1, "hello")).Error.Code);
        Assert.Empty(_world.Typing.Typed);
    }

    [Fact]
    public async Task A_message_for_the_conversation_before_is_refused()
    {
        var sent = await _world.Send(1, "hello", SessionChatWorld.Conversation(startTicks: 9));

        Assert.Equal(SindriErrors.SessionConversationChanged.Code, sent.Error.Code);
        Assert.Empty(_world.Typing.Typed);
    }

    [Fact]
    public async Task A_message_refused_because_the_agent_asks_keeps_its_id_free()
    {
        _world.Typing.Answer = MateSend.Asking;
        var asking = await _world.Send(1, "hello");
        _world.Typing.Answer = MateSend.Delivered;

        Assert.Equal(SindriErrors.SessionAsking.Code, asking.Error.Code);
        Assert.Equal("delivered", (await _world.Send(1, "hello")).Value.Outcome);
    }

    [Fact]
    public async Task Nothing_is_typed_to_an_agent_that_is_reported_as_asking_and_the_id_stays_free()
    {
        _world.Observe(SessionChatWorld.InTmux(state: SessionState.Asking));
        var asking = await _world.Send(1, "hello");

        Assert.Equal(SindriErrors.SessionAsking.Code, asking.Error.Code);
        Assert.Empty(_world.Typing.Typed);
        _world.Observe(SessionChatWorld.InTmux());
        Assert.Equal("delivered", (await _world.Send(1, "hello")).Value.Outcome);
    }

    [Theory]
    [InlineData("exit")]
    [InlineData("  Quit ")]
    [InlineData("\u200bEXIT")]
    public async Task A_word_that_would_end_the_agent_is_refused(string text)
    {
        var refused = await _world.Send(1, text);

        Assert.Equal(SindriErrors.InvalidInput.Code, refused.Error.Code);
        Assert.Contains("would end the agent", refused.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_world.Typing.Typed);
    }

    [Theory]
    [InlineData("exit the loop early")]
    [InlineData("how do I quit?")]
    public async Task The_same_word_inside_a_sentence_is_a_message(string text) => Assert.Equal("delivered", (await _world.Send(1, text)).Value.Outcome);

    [Theory]
    [InlineData("/clear")]
    [InlineData("!ls")]
    [InlineData("? help")]
    [InlineData("two\nlines")]
    [InlineData("")]
    public async Task Text_that_would_not_be_a_message_is_refused(string text)
    {
        Assert.Equal(SindriErrors.InvalidInput.Code, (await _world.Send(1, text)).Error.Code);
        Assert.Empty(_world.Typing.Typed);
    }

    [Fact]
    public async Task An_agent_session_cant_speak_as_the_owner()
    {
        var sent = await _world.Send(1, "hello", caller: A.Caller().Session().Build());

        Assert.Equal(SindriErrors.AuthRefused.Code, sent.Error.Code);
        Assert.Empty(_world.Typing.Typed);
    }
}
