using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.WakeCardAgent;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>What the card's read says about replies that wait (issue 6694): a card without an agent is no failed read, so the rows and the way to take them back stay.</summary>
public sealed partial class CardReplyServiceTests
{
    private const string NoAgent = "Waiting, no agent runs. You can take the message back.";
    private const string AgentTakesIt = "Your message is waiting and goes in when the agent takes it.";
    private const string AnotherAgent = "Another agent works on this card now. Send it to that one, or take it back.";

    [Fact]
    public async Task A_waiting_reply_stays_on_the_card_when_its_agent_ended_and_is_taken_back()
    {
        var w = await World.Start(_home.Path);
        await w.Keep(First, _launch);
        _ = w.Views.Ended.Add(_launch);
        _ = w.Views.Ended.Add(_runLaunch);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var ended = await ReadReplies(w);
        var back = await new CancelCardWakeService(w.Wakes, w.Slice.Callers).Handle(new CancelCardWakeRequest(First), Token);
        var after = await ReadReplies(w);

        Assert.True(ended.IsSuccess, ended.IsError ? ended.Error.Message : null);
        var row = Assert.Single(ended.Value.Waiting!);
        Assert.Equal((First, NoAgent, Line, "owner"), (row.ReplyId.Value, row.Note, row.Text, row.From));
        Assert.Equal(("cancelled", Line), (back.Value.Outcome, back.Value.Text));
        Assert.Null(after.Value.Waiting);
    }

    [Fact]
    public async Task A_waiting_reply_stays_on_the_card_when_the_terminal_takes_no_input()
    {
        var w = await World.Start(_home.Path);
        await w.Keep(First, _launch);

        // why: a card whose agent runs in a terminal never reaches the run store, the ledger or the event factory
        var read = await ReadReplies(w, targets: new CardReplyTargets(new OneLaunch(), null!, null!, null!, new NoInput(), w.Files));

        Assert.True(read.IsSuccess, read.IsError ? read.Error.Message : null);
        Assert.Equal(AgentTakesIt, Assert.Single(read.Value.Waiting!).Note);
    }

    [Fact]
    public async Task A_waiting_reply_stays_on_a_card_that_became_hands_off()
    {
        var w = await World.Start(_home.Path);
        await w.Keep(First, _launch);

        var read = await ReadReplies(w, handsOff: true);

        Assert.True(read.IsSuccess, read.IsError ? read.Error.Message : null);
        Assert.Equal(First, Assert.Single(read.Value.Waiting!).ReplyId.Value);
    }

    [Fact]
    public async Task A_reply_written_for_an_agent_that_another_one_replaced_says_so()
    {
        var w = await World.Start(_home.Path);
        await w.Keep(First, _launch);
        _ = w.Views.Ended.Add(_launch);

        var read = await ReadReplies(w);

        Assert.Equal(AnotherAgent, Assert.Single(read.Value.Waiting!).Note);
    }

    [Fact]
    public async Task A_reply_store_that_cannot_be_read_still_fails_the_read()
    {
        var w = await World.Start(_home.Path);
        await w.Keep(First, _launch);
        _ = w.Views.Ended.Add(_launch);
        _ = w.Views.Ended.Add(_runLaunch);

        var read = await ReadReplies(w, store: new UnreadableReplies());

        Assert.Equal("SND-API-001", read.Error.Code);
    }

    [Fact]
    public async Task The_seat_lists_the_waiting_message_of_an_agent_that_ended()
    {
        var w = await World.Start(_home.Path);
        await w.Keep(First, _launch);
        _ = w.Views.Ended.Add(_launch);
        _ = w.Views.Ended.Add(_runLaunch);

        var seat = await Seat(w);

        Assert.True(seat.IsSuccess, seat.IsError ? seat.Error.Message : null);
        Assert.Equal((First, 1, "none"), (Assert.Single(seat.Value.Waiting).Request, seat.Value.Queued, seat.Value.Route));
    }

    private static async Task<Result<CardReplyState>> ReadReplies(World w, CardReplyTargets? targets = null, ICardReplyStore? store = null, bool handsOff = false)
    {
        var views = new OneLaunch();
        var reader = new CardReplyReader(new BoardReplyHistory(views), store ?? new NoCardReplies(), targets ?? w.Targets, views, new SaidNothing(), w.Wakes);
        var detail = (await w.Cards.Get(_card, Token)).Value!;
        var read = await reader.Read(detail with { Card = detail.Card with { HandsOff = handsOff } }, before: null, limit: 25, Token);
        return read.IsError ? read.Error : read.Value.State;
    }

    private sealed class SaidNothing : IAgentLastMessage
    {
        public ValueTask<string?> Of(string agentSession, CancellationToken cancellationToken) => ValueTask.FromResult<string?>(null);
    }

    /// <summary>A reply store whose file can't be read.</summary>
    private sealed class UnreadableReplies : ICardReplyStore
    {
        public ValueTask<Result<SavedCardReply?>> Find(BoardCardId card, BoardReplyId reply, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardReplyRequested?>> Pending(BoardCardId card, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<BoardCardReplyRequested?>>(SindriErrors.NotRunning.With("broken on purpose"));

        public Result<ICardReplyAttempt> Open(BoardCardReplyRequested request) => throw new NotSupportedException();
    }
}
