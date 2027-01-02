using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Sindri types only to an agent that has started: text typed earlier can get lost.</summary>
public sealed partial class CardReplyServiceTests
{
    [Fact]
    public async Task Nothing_is_typed_into_an_agent_that_never_reported_itself()
    {
        var w = await World.Start(_home.Path);
        await w.Keep(First);
        _ = w.Files.Reporting.Remove(_launch);
        w.Files.Await(_launch);

        Assert.True((await w.Delivery.Pass(Token)).IsSuccess);

        Assert.Empty(w.Terminal.Sent);
        Assert.Equal(CardWakeState.Waiting, (await w.Wakes.Find(First, Token)).Value!.State);
    }

    [Fact]
    public async Task The_waiting_message_is_typed_once_after_the_agent_reported_itself()
    {
        var w = await World.Start(_home.Path);
        await w.Keep(First);
        w.EndTurn();

        Assert.True((await w.Delivery.Pass(Token)).IsSuccess);
        Assert.True((await w.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal([Line], w.Terminal.Sent);
    }

    [Fact]
    public async Task A_reply_to_an_agent_that_has_not_started_types_nothing_and_keeps_its_id_free()
    {
        var w = await World.Start(_home.Path);
        w.Files.Await(_launch);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var early = await w.Reply(First);
        var typedEarly = w.Terminal.Sent.Count;
        w.Files.Start(_launch);
        var later = await w.Reply(First);

        Assert.True(early.IsError);
        Assert.Contains("has not heard from this agent", early.Error.Message, StringComparison.Ordinal);
        Assert.Equal(0, typedEarly);
        Assert.True(later.IsSuccess, later.IsError ? later.Error.Message : null);
        Assert.Equal("delivered", later.Value.Outcome);
    }

    [Fact]
    public async Task A_reply_that_may_wait_is_kept_for_an_agent_that_has_not_started_and_typed_after_it_did()
    {
        var w = await World.Start(_home.Path);
        w.Files.Await(_launch);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var kept = await w.Reply(First, Line, ["queued"]);
        Assert.True((await w.Delivery.Pass(Token)).IsSuccess);
        var typedEarly = w.Terminal.Sent.Count;
        w.Files.Start(_launch);
        w.EndTurn();
        w.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.True((await w.Delivery.Pass(Token)).IsSuccess);

        Assert.True(kept.IsSuccess, kept.IsError ? kept.Error.Message : null);
        Assert.Equal("queued", kept.Value.Outcome);
        Assert.Equal(0, typedEarly);
        Assert.Equal([Line], w.Terminal.Sent);
    }

    [Fact]
    public async Task A_card_says_after_a_while_that_the_agent_has_not_been_heard_from()
    {
        var (w, first, asked) = await Running();
        _ = w.Files.Reporting.Add(asked.Launch);
        w.Files.Await(asked.Launch);
        await w.Keep(Second, asked.Launch);
        w.Slice.Clock.Advance(TimeSpan.FromMinutes(3));
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        var waiting = Assert.Single((await first.Seat()).Value.Waiting);

        Assert.Contains("has not heard from this agent", waiting.Note, StringComparison.Ordinal);
        Assert.Empty(w.Terminal.Sent);
    }
}
