using System.Security.Cryptography;
using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Core.TerminalDelivery;
using Aw.Sindri.Features.WakeCardAgent;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A reply that waits for the end of the agent's turn, and each place where the process can stop on its way.</summary>
public sealed partial class CardReplyServiceTests
{
    private static readonly string[] _queued = ["queued"];

    [Fact]
    public async Task A_reply_in_a_turn_waits_and_is_typed_once_at_its_end_in_order()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = w.Files.Reporting.Add(_launch);

        var first = await w.Reply(First, Line, _queued);
        var older = await w.Reply(Second, "later");
        var second = await w.Reply(Second, "later", _queued);
        Assert.True((await w.Delivery.Pass(Token)).IsSuccess);
        Assert.Empty(w.Terminal.Sent);

        w.EndTurn();
        Assert.True((await w.Delivery.Pass(Token)).IsSuccess);
        Assert.True((await w.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal("queued", first.Value.Outcome);
        Assert.True(older.IsError);
        Assert.Equal("queued", second.Value.Outcome);
        Assert.Equal([Line], w.Terminal.Sent);
        Assert.Equal("delivered", (await w.Reply(First, Line, _queued)).Value.Outcome);
        Assert.Equal(1, await w.Count(EventTypes.BoardCardReplied));
    }

    [Fact]
    public async Task A_stop_after_the_mark_leaves_the_message_uncertain_and_never_typed()
    {
        var w = await World.Start(_home.Path);
        await w.Keep(First);
        _ = await w.Wakes.Take(_card, ownerOnly: false, Token);

        Assert.True((await w.Delivery.Start(Token)).IsSuccess);
        w.EndTurn();
        Assert.True((await w.Delivery.Pass(Token)).IsSuccess);

        Assert.Empty(w.Terminal.Sent);
        Assert.Equal(CardWakeState.Uncertain, (await w.Wakes.Find(First, Token)).Value!.State);
    }

    [Fact]
    public async Task A_stop_after_the_typing_leaves_the_message_uncertain_and_it_is_not_typed_again()
    {
        var w = await World.Start(_home.Path);
        await w.Keep(First);
        _ = await w.Wakes.Take(_card, ownerOnly: false, Token);
        _ = await w.Terminal.Send(_launch, Line, Token);

        Assert.True((await w.Delivery.Start(Token)).IsSuccess);
        w.EndTurn();
        Assert.True((await w.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal([Line], w.Terminal.Sent);
        Assert.Equal(CardWakeState.Uncertain, (await w.Wakes.Find(First, Token)).Value!.State);
    }

    [Fact]
    public async Task A_stop_before_the_history_line_writes_it_once_at_the_next_start()
    {
        var w = await World.Start(_home.Path);
        await w.Keep(First);
        _ = await w.Wakes.Take(_card, ownerOnly: false, Token);
        _ = await w.Wakes.Settle(First, proven: true, Token);

        Assert.True((await w.Delivery.Start(Token)).IsSuccess);
        Assert.True((await w.Delivery.Start(Token)).IsSuccess);

        Assert.Equal(1, await w.Count(EventTypes.BoardCardReplied));
        Assert.Empty((await w.Wakes.Unrecorded(Token)).Value);
    }

    [Fact]
    public async Task A_message_the_terminal_refused_five_times_stays_and_is_not_tried_again()
    {
        var w = await World.Start(_home.Path);
        await w.Keep(First);
        for (var i = 0; i < CardWake.MaxTries; i++)
        {
            Assert.NotNull((await w.Wakes.Take(_card, ownerOnly: false, Token)).Value);
            _ = await w.Wakes.Requeue(First, Token);
        }

        Assert.Null((await w.Wakes.Take(_card, ownerOnly: false, Token)).Value);
        Assert.Equal(CardWakeState.Waiting, (await w.Wakes.Find(First, Token)).Value!.State);
    }

    [Fact]
    public async Task A_waiting_message_is_taken_back_by_the_owner_and_by_no_agent_session()
    {
        var w = await World.Start(_home.Path);
        await w.Keep(First);
        var cancel = new CancelCardWakeService(w.Wakes, w.Slice.Callers);

        using (w.Slice.Callers.Enter(A.Caller().Session().Build()))
        {
            Assert.True((await cancel.Handle(new CancelCardWakeRequest(First), Token)).IsError);
        }

        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        Assert.Equal("cancelled", (await cancel.Handle(new CancelCardWakeRequest(First), Token)).Value.Outcome);
        w.EndTurn();
        Assert.True((await w.Delivery.Pass(Token)).IsSuccess);

        Assert.Empty(w.Terminal.Sent);
    }

    [Fact]
    public async Task A_take_back_after_the_sending_started_says_so_and_the_message_arrives()
    {
        var w = await World.Start(_home.Path);
        await w.Keep(First);
        _ = await w.Wakes.Take(_card, ownerOnly: false, Token);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var late = await new CancelCardWakeService(w.Wakes, w.Slice.Callers).Handle(new CancelCardWakeRequest(First), Token);
        _ = await w.Wakes.Settle(First, proven: true, Token);

        Assert.Equal("SND-WAKE-013", late.Error.Code);
        Assert.Equal(CardWakeState.Delivered, (await w.Wakes.Find(First, Token)).Value!.State);
    }

    [Fact]
    public async Task A_released_message_sent_again_says_to_use_a_new_id()
    {
        var w = await World.Start(_home.Path);
        await w.Keep(First);
        _ = await w.Wakes.Take(_card, ownerOnly: false, Token);
        _ = await w.Wakes.Settle(First, proven: false, Token);
        _ = await w.Wakes.Release(_card, First, Token);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var again = await w.Reply(First, Line, _queued);

        Assert.Contains("new id", again.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_paired_phones_waiting_reply_is_its_own_and_it_gets_the_whole_text_back_each_time_it_asks()
    {
        var w = await World.Start(_home.Path);
        _ = w.Files.Reporting.Add(_launch);
        var text = new string('x', 500);
        using var caller = w.Slice.Callers.Enter(CallerContext.Remote(DeviceId.From("dev_" + new string('0', 32)), new SequentialIdGenerator()));
        var cancel = new CancelCardWakeService(w.Wakes, w.Slice.Callers);

        Assert.Equal("queued", (await w.Reply(First, text, _queued)).Value.Outcome);
        Assert.Equal("phone", (await w.Wakes.Find(First, Token)).Value!.Source);
        var taken = await cancel.Handle(new CancelCardWakeRequest(First), Token);
        var again = await cancel.Handle(new CancelCardWakeRequest(First), Token);

        Assert.Equal((text, text), (taken.Value.Text, again.Value.Text));
    }

    [Fact]
    public async Task A_persons_message_is_not_typed_into_an_agent_they_did_not_see()
    {
        var w = await World.Start(_home.Path);
        await w.Keep(First, _runLaunch);
        w.EndTurn();

        Assert.True((await w.Delivery.Pass(Token)).IsSuccess);

        Assert.Empty(w.Terminal.Sent);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        Assert.Equal("delivered", (await w.Reply(Second, "to you", _queued)).Value.Outcome);
    }

    [Fact]
    public async Task A_persons_message_follows_the_same_conversation_into_a_new_launch()
    {
        var w = await World.Start(_home.Path);
        w.Views.Session = SessionId.From("5e55e55e-0000-4000-8000-000000000001");
        await w.Keep(First, _runLaunch);
        w.EndTurn();

        Assert.True((await w.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal([_launch], w.Terminal.SentTo);
    }

    [Fact]
    public async Task What_Sindri_sends_by_itself_goes_to_the_runs_agent_and_never_to_a_linked_one()
    {
        var w = await World.Start(_home.Path);
        await w.Keep(First, aimed: null, source: "workflow");
        w.EndTurn();
        _ = w.Files.Reporting.Add(_runLaunch);
        w.Files.EndTurn(_runLaunch, w.Slice.Clock.GetUtcNow());

        Assert.True((await w.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal([_runLaunch], w.Terminal.SentTo);
    }

    [Fact]
    public async Task A_row_whose_id_is_no_reply_id_does_not_stop_the_other_messages()
    {
        var w = await World.Start(_home.Path);
        await w.Keep("not-a-reply-id");
        _ = await w.Wakes.Take(_card, ownerOnly: false, Token);
        _ = await w.Wakes.Settle("not-a-reply-id", proven: true, Token);
        await w.Keep(First);
        w.EndTurn();

        Assert.True((await w.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal([Line], w.Terminal.Sent);
    }

    [Fact]
    public async Task A_message_given_up_for_a_gone_agent_holds_nothing_back()
    {
        var w = await World.Start(_home.Path);
        await w.Keep(First, _runLaunch);
        for (var i = 0; i < CardWake.MaxTries; i++)
        {
            _ = await w.Wakes.Take(_card, ownerOnly: false, Token);
            _ = await w.Wakes.Requeue(First, Token);
        }

        await w.Keep(Second, _launch);
        w.EndTurn();

        Assert.True((await w.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal([Line], w.Terminal.Sent);
    }

    [Fact]
    public async Task A_waiting_reply_is_stored_redacted()
    {
        var w = await World.Start(_home.Path);
        _ = w.Files.Reporting.Add(_launch);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        _ = await w.Reply(First, "the password is hunter2", _queued);

        Assert.Equal("the password is [redacted]", (await w.Wakes.Find(First, Token)).Value!.Payload);
    }

    [Fact]
    public async Task A_send_that_throws_leaves_the_message_uncertain_and_not_stuck()
    {
        var w = await World.Start(_home.Path);
        await w.Keep(First);
        w.Terminal.Hold = Task.FromException<CardReplySend>(new InvalidOperationException("tmux is gone"));
        w.EndTurn();

        Assert.True((await w.Delivery.Pass(Token)).IsError);

        Assert.Equal(CardWakeState.Uncertain, (await w.Wakes.Find(First, Token)).Value!.State);
    }

    [Fact]
    public async Task One_cards_error_does_not_keep_the_next_card_waiting()
    {
        var w = await World.Start(_home.Path);
        var other = BoardCardId.From("crd-0");
        _ = await w.Wakes.Add(new NewCardWake(other, Second, "h", "elsewhere", "owner"), Token);
        await w.Keep(First);
        w.Cards.Broken = other;
        w.EndTurn();

        Assert.True((await w.Delivery.Pass(Token)).IsError);

        Assert.Equal([Line], w.Terminal.Sent);
    }

    [Fact]
    public async Task The_Mate_takes_no_message_back()
    {
        var w = await World.Start(_home.Path);
        await w.Keep(First);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build() with { IsMate = true });

        var refused = await new CancelCardWakeService(w.Wakes, w.Slice.Callers).Handle(new CancelCardWakeRequest(First), Token);

        Assert.True(refused.IsError);
        Assert.Equal(CardWakeState.Waiting, (await w.Wakes.Find(First, Token)).Value!.State);
    }

    private sealed partial record World
    {
        public required LiveLaunch Views { get; init; }

        public required OneCard Cards { get; init; }

        public void EndTurn() => Files.EndTurn(_launch, Slice.Clock.GetUtcNow());

        public async Task Keep(string id, LaunchId? aimed = null, string source = "owner")
        {
            _ = Files.Reporting.Add(_launch);
            var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Line)));
            _ = await Wakes.Add(new NewCardWake(_card, id, hash, Line, source) { Actor = "human:cli", Launch = aimed?.Value }, Token);
        }
    }
}
