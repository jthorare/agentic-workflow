using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// Regression tests for Antigravity attended card wakes and non-Claude session provider prefixes:
/// (1) an Antigravity card agent with turn-end hooks transitions to 'idle' and receives wakes;
/// (2) wake responses, seats, links and failure seats carry the agent's real provider prefix, never hardcoded 'claude-code/'.
/// </summary>
public sealed partial class CardReplyServiceTests
{
    [Fact]
    public async Task An_antigravity_card_agent_that_reports_turn_ends_flips_to_idle_and_receives_wakes()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, waker, asked) = await Ran(w, "antigravity");
        first.Views.Launches.Add(Running(asked) with { Target = AgentId.From("antigravity") });
        _ = w.Files.Reporting.Add(asked.Launch);
        w.Files.Start(asked.Launch);

        var working = (await first.Seat()).Value;
        var queued = await waker.Handle(Wake(Second, text: Typed), Token);
        w.Files.EndTurn(asked.Launch, w.Slice.Clock.GetUtcNow());
        var idle = (await first.Seat()).Value;
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal(("working", "antigravity", "antigravity/" + LaunchSessionName.For(asked.Launch)), (working.State, working.Provider, working.Session));
        Assert.Equal("queued", queued.Value.Outcome);
        Assert.Equal("antigravity/" + LaunchSessionName.For(asked.Launch), queued.Value.Session);
        Assert.Equal(("idle", "antigravity", "antigravity/" + LaunchSessionName.For(asked.Launch)), (idle.State, idle.Provider, idle.Session));
        Assert.Equal([Typed], w.Terminal.Sent);
    }

    [Theory]
    [InlineData("antigravity")]
    [InlineData("codex")]
    public async Task Starting_waking_and_resuming_a_non_claude_card_agent_uses_its_provider_prefix(string provider)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();

        var started = await waker.Handle(Choose(First, provider), Token);
        var repeated = await waker.Handle(Choose(First, provider), Token);
        var asked = Assert.Single(await Requests(w));
        var expected = $"{provider}/{LaunchSessionName.For(asked.Launch)}";
        var startingSeat = (await first.Seat()).Value;

        Assert.True(started.IsSuccess, started.IsError ? started.Error.Message : null);
        Assert.Equal(expected, started.Value.Session);
        Assert.Equal(expected, repeated.Value.Session);
        Assert.Equal(expected, Assert.Single(first.Cards.Linked).Reference);
        Assert.Equal((provider, expected), (startingSeat.Provider, startingSeat.Session));

        // Ended -> seat and resume both preserve the provider prefix, including idempotent retries before projection.
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, Target = AgentId.From(provider) });
        var endedSeat = (await first.Seat()).Value;
        var resumed = await waker.Handle(Wake(Second, text: string.Empty), Token);
        var resumedAgain = await waker.Handle(Wake(Second, text: string.Empty), Token);
        var next = (await Requests(w))[1];
        var nextExpected = $"{provider}/{LaunchSessionName.For(next.Launch)}";
        var queuedWhileResuming = await waker.Handle(Wake(Third, text: Typed), Token);
        var queuedRepeated = await waker.Handle(Wake(Third, text: Typed), Token);

        Assert.Equal((provider, expected), (endedSeat.Provider, endedSeat.Session));
        Assert.True(resumed.IsSuccess, resumed.IsError ? resumed.Error.Message : null);
        Assert.Equal(nextExpected, resumed.Value.Session);
        Assert.Equal(nextExpected, resumedAgain.Value.Session);
        Assert.Equal(nextExpected, queuedWhileResuming.Value.Session);
        Assert.Equal(nextExpected, queuedRepeated.Value.Session);
        Assert.Equal(nextExpected, first.Cards.Linked[^1].Reference);
    }

    [Fact]
    public async Task A_failed_non_claude_card_start_reports_its_provider_prefix_in_last_failure_session()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, _, asked) = await Ran(w, "antigravity");
        first.Views.Launches.Add(Failed(asked) with { Code = SindriErrors.LaunchTimedOut.Code, Message = "timed out", Target = AgentId.From("antigravity") });

        var seat = (await first.Seat()).Value;

        Assert.NotNull(seat.LastFailure);
        Assert.Equal("antigravity/" + LaunchSessionName.For(asked.Launch), seat.LastFailure.Session);
    }
}
