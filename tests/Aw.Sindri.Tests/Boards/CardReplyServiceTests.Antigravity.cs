using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.TerminalDelivery;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// Regression tests for Antigravity attended card wakes and non-Claude session provider prefixes:
/// (1) an Antigravity card agent with turn-end hooks transitions to 'idle' and receives wakes;
/// (2) wake responses, seats, links and failure seats carry the agent's real provider prefix, never hardcoded 'claude-code/'.
/// </summary>
public sealed partial class CardReplyServiceTests
{
    [Theory]
    [InlineData("codex", false)]
    [InlineData("codex", true)]
    [InlineData("antigravity", true)]
    public async Task An_idle_prompt_releases_one_waiting_wake_after_a_missed_stop(string provider, bool registered)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, waker, asked) = await Ran(w, provider);
        first.Views.Launches.Add(Running(asked) with { Target = AgentId.From(provider) });
        if (registered)
        {
            _ = w.Files.Reporting.Add(asked.Launch);
        }

        w.Files.Start(asked.Launch);
        w.Files.Prompt(asked.Launch, w.Slice.Clock.GetUtcNow());
        Assert.Equal("queued", (await waker.Handle(Wake(Second, text: Typed), Token)).Value.Outcome);
        Assert.Equal("queued", (await waker.Handle(Wake(Third, text: Line), Token)).Value.Outcome);
        Assert.Equal("working", (await first.Seat()).Value.State);

        w.Terminal.IdleProvider = provider;
        w.Files.SetToolRunning(asked.Launch, running: true);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        Assert.Empty(w.Terminal.Sent);
        w.Files.SetToolRunning(asked.Launch, running: false);

        Assert.Equal("idle", (await first.Seat()).Value.State);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        Assert.Equal([Typed], w.Terminal.Sent);
        Assert.Equal(Third, Assert.Single((await first.Seat()).Value.Waiting).Request);

        w.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
        w.Files.EndTurn(asked.Launch, w.Slice.Clock.GetUtcNow());
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        Assert.Equal([Typed, Line], w.Terminal.Sent);
        Assert.Empty((await first.Seat()).Value.Waiting);
    }

    [Fact]
    public async Task The_first_codex_hook_mid_pass_cannot_release_the_second_wake_first()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, waker, asked) = await Ran(w, "codex");
        first.Views.Launches.Add(Running(asked) with { Target = AgentId.From("codex") });
        w.Files.Start(asked.Launch);
        _ = await waker.Handle(Wake(Second, text: Typed), Token);
        _ = await waker.Handle(Wake(Third, text: Line), Token);
        w.Terminal.IdleProvider = "codex";
        var reads = 0;
        w.Terminal.DuringInput = () =>
        {
            if (++reads == 2)
            {
                w.Files.EndTurn(asked.Launch, w.Slice.Clock.GetUtcNow());
            }

            return TerminalInput.Ready;
        };

        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        Assert.Empty(w.Terminal.Sent);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        Assert.Equal([Typed], w.Terminal.Sent);
    }

    [Fact]
    public async Task A_tool_starting_during_the_empty_box_recheck_keeps_the_next_wake_waiting()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, waker, asked) = await Ran(w, "antigravity");
        first.Views.Launches.Add(Running(asked) with { Target = AgentId.From("antigravity") });
        _ = w.Files.Reporting.Add(asked.Launch);
        w.Files.Prompt(asked.Launch, w.Slice.Clock.GetUtcNow());
        _ = await waker.Handle(Wake(Second, text: Typed), Token);
        _ = await waker.Handle(Wake(Third, text: Line), Token);
        w.Terminal.IdleProvider = "antigravity";
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        Assert.Equal([Typed], w.Terminal.Sent);

        w.Slice.Clock.Advance(TimeSpan.FromSeconds(31));
        var reads = 0;
        w.Terminal.DuringCapture = () =>
        {
            w.Files.SetToolRunning(asked.Launch, running: ++reads == 2);
            return true;
        };

        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        Assert.Equal([Typed], w.Terminal.Sent);
        Assert.Equal(Third, Assert.Single((await first.Seat()).Value.Waiting).Request);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_prompt_that_becomes_idle_during_a_pass_cannot_let_the_second_wake_overtake_the_first(bool inputTimedOut)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, waker, asked) = await Ran(w, "codex");
        first.Views.Launches.Add(Running(asked) with { Target = AgentId.From("codex") });
        w.Files.Prompt(asked.Launch, w.Slice.Clock.GetUtcNow());
        _ = await waker.Handle(Wake(Second, text: Typed), Token);
        _ = await waker.Handle(Wake(Third, text: Line), Token);
        w.Terminal.IdleProvider = "codex";
        var reads = 0;
        if (inputTimedOut)
        {
            w.Terminal.DuringInput = () => ++reads == 1 ? TerminalInput.Unknown : TerminalInput.Ready;
        }
        else
        {
            w.Terminal.DuringCapture = () => ++reads > 1;
        }

        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        Assert.Empty(w.Terminal.Sent);
        Assert.Equal(1, reads);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        Assert.Equal([Typed], w.Terminal.Sent);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_new_prompt_during_capture_keeps_a_direct_reply_queued(bool staleStop)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        w.Views.Target = AgentId.From("codex");
        if (staleStop)
        {
            w.Files.EndTurn(_launch, w.Slice.Clock.GetUtcNow());
        }

        w.Files.Prompt(_launch, w.Slice.Clock.GetUtcNow());
        Assert.Equal("queued", (await w.Reply(First, Line, _queued)).Value.Outcome);
        w.Terminal.IdleProvider = "codex";
        w.Terminal.DuringCapture = () =>
        {
            w.Files.Prompt(_launch, w.Slice.Clock.GetUtcNow().AddSeconds(1));
            return true;
        };

        Assert.True((await w.Delivery.Pass(Token)).IsSuccess);
        Assert.Empty(w.Terminal.Sent);
        w.Terminal.DuringCapture = null;
        Assert.True((await w.Delivery.Pass(Token)).IsSuccess);
        Assert.Equal([Line], w.Terminal.Sent);
    }

    [Fact]
    public async Task A_codex_stop_counts_even_when_the_hooks_came_from_the_users_settings()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, waker, asked) = await Ran(w, "codex");
        first.Views.Launches.Add(Running(asked) with { Target = AgentId.From("codex") });
        w.Files.EndTurn(asked.Launch, w.Slice.Clock.GetUtcNow());
        Assert.Equal("working", (await first.Seat()).Value.State);
        w.Terminal.IdleProvider = "codex";

        Assert.Equal("idle", (await first.Seat()).Value.State);
        Assert.Equal("delivered", (await waker.Handle(Wake(Second, text: Typed), Token)).Value.Outcome);
        Assert.Equal([Typed], w.Terminal.Sent);
    }

    [Fact]
    public async Task A_codex_prompt_hook_alone_never_authorizes_an_immediate_reply()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        w.Views.Target = AgentId.From("codex");
        w.Files.Prompt(_launch, w.Slice.Clock.GetUtcNow());

        Assert.True((await w.Reply(First)).IsError);
        Assert.Empty(w.Terminal.Sent);
    }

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
