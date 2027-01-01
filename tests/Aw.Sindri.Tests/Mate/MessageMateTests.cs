using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Features.Mate;

namespace Aw.Sindri.Tests.Mate;

/// <summary>A message to the Mate is typed at most once (issue 5668).</summary>
[Lane(TestLane.Unit)]
public sealed class MessageMateTests
{
    private readonly MateChatWorld _world = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(MateSend.Delivered, "delivered")]
    [InlineData(MateSend.Sent, "sent")]
    [InlineData(MateSend.Uncertain, "uncertain")]
    public async Task The_same_id_is_typed_once_and_answers_the_same_again(MateSend send, string outcome)
    {
        _world.Terminal.Answer = send;

        var first = await Send(1, "hello");
        var again = await Send(1, "hello");

        Assert.Equal((outcome, outcome), (first.Value.Outcome, again.Value.Outcome));
        Assert.Equal([(null, "hello")], _world.Terminal.Typed);
    }

    [Fact]
    public async Task A_text_that_got_no_enter_says_where_it_stands_and_is_never_typed_again()
    {
        _world.Terminal.Answer = MateSend.NotEntered;

        var first = await Send(1, "hello");
        var again = await Send(1, "hello");
        _world.Terminal.Answer = MateSend.Delivered;
        var next = await Send(2, "and this");

        Assert.Equal("Your text stands in the Mate's input box. Sindri did not press Enter, because it can't tell the box from a question. Open the Mate's terminal and press Enter yourself.", first.Error.Message);
        Assert.Equal(first.Error.Message, again.Error.Message);
        Assert.Equal("delivered", next.Value.Outcome);
        Assert.Equal(["hello", "and this"], _world.Terminal.Typed.Select(static t => t.Line), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Two_calls_at_once_with_one_id_type_once()
    {
        var answers = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => Send(1, "hello"), Token)));

        Assert.All(answers, static a => Assert.Equal("delivered", a.Value.Outcome));
        _ = Assert.Single(_world.Terminal.Typed);
    }

    [Fact]
    public async Task The_same_id_with_another_text_is_refused()
    {
        _ = await Send(1, "hello");

        Assert.Equal(SindriErrors.MateMessageRefused.Code, (await Send(1, "bye")).Error.Code);
        _ = Assert.Single(_world.Terminal.Typed);
    }

    [Fact]
    public async Task The_receipt_is_saved_before_anything_is_typed()
    {
        MateReceipt? seen = null;
        _world.Terminal.Before = () => seen = Assert.Single(_world.Receipts.Saved.Kept);

        _ = await Send(1, "hello");

        Assert.NotNull(seen);
        Assert.Null(seen.Outcome);
        Assert.Equal(MateSend.Delivered, Assert.Single(_world.Receipts.Saved.Kept).Outcome);
    }

    [Fact]
    public async Task After_a_crash_while_typing_the_id_is_uncertain_and_never_typed_again()
    {
        _world.Terminal.Before = static () => throw new InvalidOperationException("the process died here");
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => Send(1, "hello"));
        _world.Terminal.Before = null;

        Assert.Equal("uncertain", (await Send(1, "hello")).Value.Outcome);
        Assert.Empty(_world.Terminal.Typed);
    }

    [Fact]
    public async Task Nothing_is_typed_when_the_receipt_cannot_be_saved()
    {
        _world.Receipts.Full = true;

        Assert.Equal(SindriErrors.MateReceiptsInvalid.Code, (await Send(1, "hello")).Error.Code);
        Assert.Empty(_world.Terminal.Typed);
    }

    [Fact]
    public async Task An_id_whose_receipt_was_cleaned_up_is_refused_and_not_typed_again()
    {
        for (var i = 1; i <= MateReceipts.Most + 1; i++)
        {
            Assert.True((await Send(i, "hello")).IsSuccess);
        }

        var typed = _world.Terminal.Typed.Count;

        Assert.Equal(SindriErrors.MateMessageRefused.Code, (await Send(1, "hello")).Error.Code);
        Assert.Equal("delivered", (await Send(2, "hello")).Value.Outcome);
        Assert.Equal(typed, _world.Terminal.Typed.Count);
    }

    [Theory]
    [InlineData(MateSend.Asking, "SND-MATE-011")]
    [InlineData(MateSend.Refused, "SND-MATE-009")]
    [InlineData(MateSend.Starting, "SND-MATE-009")]
    public async Task What_was_not_typed_may_be_sent_again_under_its_id(MateSend send, string code)
    {
        _world.Terminal.Answer = send;
        Assert.Equal(code, (await Send(1, "hello")).Error.Code);
        Assert.Empty(_world.Receipts.Saved.Kept);
        _world.Terminal.Answer = MateSend.Delivered;

        Assert.Equal("delivered", (await Send(1, "hello")).Value.Outcome);
    }

    [Fact]
    public async Task A_mate_that_has_not_started_says_where_to_look()
    {
        _world.Terminal.Answer = MateSend.Starting;

        var refused = (await Send(1, "hello")).Error;

        Assert.Contains("nothing was typed", refused.Message, StringComparison.Ordinal);
        Assert.Contains("open the Mate's terminal and see what it is waiting for", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_text_for_an_old_conversation_is_not_typed_into_the_new_one()
    {
        _world.Observe(MateChatWorld.InTmux("next"));

        Assert.Equal(SindriErrors.MateConversationChanged.Code, (await Send(1, "hello")).Error.Code);
        Assert.Empty(_world.Terminal.Typed);
        Assert.Empty(_world.Receipts.Saved.Kept);
    }

    // why: the answer to a lost send must come through also after a restart of the Mate
    [Fact]
    public async Task A_repeat_answers_also_in_a_new_conversation()
    {
        _ = await Send(1, "hello");
        _world.Observe(MateChatWorld.InTmux("next"));

        Assert.Equal("delivered", (await Send(1, "hello")).Value.Outcome);
        _ = Assert.Single(_world.Terminal.Typed);
    }

    // why: the list of sessions is seconds old, and the same session id can live on in another process
    [Fact]
    public async Task A_text_for_the_process_before_is_not_typed_into_the_next_one()
    {
        _world.Observe(MateChatWorld.InTmux(startTicks: 20, pid: 2));

        Assert.Equal(SindriErrors.MateConversationChanged.Code, (await Send(1, "hello")).Error.Code);
        Assert.Empty(_world.Terminal.Typed);
    }

    [Fact]
    public async Task A_mate_replaced_since_the_last_look_gets_nothing()
    {
        _world.Terminal.Holds = static _ => false;

        Assert.Equal(SindriErrors.MateChatUnavailable.Code, (await Send(1, "hello")).Error.Code);
        Assert.Empty(_world.Terminal.Typed);
    }

    [Fact]
    public async Task A_mate_replaced_while_the_receipt_is_saved_gets_nothing()
    {
        _world.Terminal.Before = () => _world.Terminal.Holds = static _ => false;

        Assert.Equal(SindriErrors.MateChatUnavailable.Code, (await Send(1, "hello")).Error.Code);
        Assert.Empty(_world.Terminal.Typed);
        Assert.Empty(_world.Receipts.Saved.Kept);
    }

    // why: "/clear" ends the conversation, and "!rm" runs in a shell
    [Theory]
    [InlineData("/clear")]
    [InlineData("  /clear")]
    [InlineData("\n/clear")]
    [InlineData("\r\n \t!ls")]
    [InlineData("!ls")]
    [InlineData("\u00a0/clear")]
    [InlineData("\ufeff/clear")]
    [InlineData("\u200b/clear")]
    [InlineData("\u2060!ls")]
    public async Task A_command_of_the_agent_is_refused_before_anything_is_typed(string text)
    {
        var sent = await Send(1, text);

        Assert.Equal(SindriErrors.InvalidInput.Code, sent.Error.Code);
        Assert.Contains("only work in the terminal", sent.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_world.Terminal.Typed);
        Assert.Empty(_world.Receipts.Saved.Kept);
    }

    [Theory]
    [InlineData("exit")]
    [InlineData(" QUIT ")]
    public async Task A_word_that_would_end_the_mate_is_refused(string text)
    {
        var sent = await Send(1, text);

        Assert.Equal(SindriErrors.InvalidInput.Code, sent.Error.Code);
        Assert.Contains("would end the agent", sent.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_world.Terminal.Typed);
    }

    [Theory]
    [InlineData("look at src/Sindri and/or docs")]
    [InlineData("stop!")]
    [InlineData("what does /clear do?")]
    public async Task A_slash_further_on_is_only_text(string text) => Assert.True((await Send(1, text)).IsSuccess);

    // why: in an empty box of Claude Code "?" opens its help; no agent's documentation gives "#" or "&" a meaning
    [Theory]
    [InlineData("claude-code", "?", false)]
    [InlineData("claude-code", "? what is blocked", false)]
    [InlineData("claude-code", "what is blocked?", true)]
    [InlineData("claude-code", "#5937 is that in?", true)]
    [InlineData("claude-code", "& the other one", true)]
    [InlineData("codex", "? what is blocked", true)]
    [InlineData("codex", "#5937 is that in?", true)]
    public async Task Only_a_character_that_the_agent_acts_on_is_refused(string provider, string text, bool typed)
    {
        _world.Observe(MateChatWorld.InTmux(provider: provider));

        var sent = await _world.Send().Handle(new MessageMateRequest("0193f000-0000-7000-8000-000000000001", text, MateConversation.Of(provider, MateChatWorld.Session, 1, 10)), TestContext.Current.CancellationToken);

        Assert.Equal(typed, sent.IsSuccess);
        Assert.Equal(typed ? 1 : 0, _world.Terminal.Typed.Count);
        Assert.Equal(typed ? 1 : 0, _world.Receipts.Saved.Kept.Count);
    }

    [Fact]
    public async Task Without_a_mate_nothing_is_typed()
    {
        _world.Observe();

        Assert.Equal(SindriErrors.MateChatUnavailable.Code, (await Send(1, "hello")).Error.Code);
        Assert.Empty(_world.Terminal.Typed);
    }

    [Fact]
    public async Task A_mate_in_rex_is_typed_to_in_its_block()
    {
        _world.Rex.Block = new MateRexBlock("sess-1", "blk_1");
        _world.Observe(MateChatWorld.InRex("blk_1"));

        _ = await Send(1, "hello");

        Assert.Equal([(_world.Rex.Block, "hello")], _world.Terminal.Typed);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("two\nlines")]
    [InlineData("a\rb")]
    [InlineData("esc\u001b[A")]
    [InlineData("tab\there")]
    [InlineData("line\u2028separator")]
    [InlineData("c1\u0085control")]
    public async Task A_text_that_is_not_one_plain_line_is_refused(string text)
    {
        Assert.Equal(SindriErrors.InvalidInput.Code, (await Send(1, text)).Error.Code);
        Assert.Empty(_world.Terminal.Typed);
    }

    [Fact]
    public async Task A_text_has_at_most_4000_characters()
    {
        Assert.Equal(SindriErrors.InvalidInput.Code, (await Send(1, new string('x', 4001))).Error.Code);
        Assert.True((await Send(1, new string('x', 4000))).IsSuccess);
    }

    [Theory]
    [InlineData("")]
    [InlineData("1")]
    [InlineData("0193f000-0000-4000-8000-000000000001")]
    public async Task An_id_without_a_time_is_refused(string id)
    {
        var sent = await _world.Send().Handle(new MessageMateRequest(id, "hello", MateChatWorld.Conversation()), Token);

        Assert.Equal(SindriErrors.InvalidInput.Code, sent.Error.Code);
        Assert.Empty(_world.Terminal.Typed);
    }

    private async Task<Result<MessageMateResponse>> Send(int number, string text) =>
        await _world.Send().Handle(new MessageMateRequest($"0193f000-{number:x4}-7000-8000-000000000000", text, MateChatWorld.Conversation()), Token);
}
