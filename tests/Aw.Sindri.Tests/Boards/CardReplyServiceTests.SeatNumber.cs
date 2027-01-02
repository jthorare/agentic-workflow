using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The seat's number grows with each agent of the card, and a choice of an agent is checked against it (issue 5696).</summary>
public sealed partial class CardReplyServiceTests
{
    [Fact]
    public async Task The_seat_of_a_card_with_two_agents_reads_2_and_the_model_of_the_one_that_runs()
    {
        var w = await World.Start(_home.Path);
        var first = await Never.Start(w);
        _ = first.Waker();
        var (old, now) = (Ended(SessionEndReason.Exit) with { Model = "model-old" }, Ended(SessionEndReason.Exit) with { Id = _other, Ended = null, Sequence = 2, Model = "model-now" });
        first.Views.Launches.AddRange([old, now]);
        await LinkTo(first, old.Id);
        await LinkTo(first, now.Id);

        var seat = (await first.Seat()).Value;

        Assert.Equal((2L, _other.Value, "model-now"), (seat.Generation, seat.Launch, seat.Model));
    }

    [Fact]
    public async Task A_resumed_agent_counts_and_an_opened_terminal_does_not()
    {
        var w = await World.Start(_home.Path);
        var first = await Never.Start(w);
        _ = first.Waker();
        var old = Ended(SessionEndReason.Exit);
        first.Views.Launches.AddRange([old, old with { Id = _other, Mode = LaunchMode.Resume, Ended = null, Sequence = 2 }, old with { Id = _laterStep, Mode = LaunchMode.Attach, Ended = null, Sequence = 3 }]);
        await LinkTo(first, old.Id);
        await LinkTo(first, _other);

        Assert.Equal(2L, (await first.Seat()).Value.Generation);
    }

    // a start that failed ran no agent, and a session that Sindri did not launch is not one of its own
    [Fact]
    public async Task A_failed_start_and_a_foreign_session_leave_the_seat_at_0()
    {
        var w = await World.Start(_home.Path);
        var first = await Never.Start(w);
        _ = first.Waker();
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { State = LaunchState.Failed, Code = "SND-LAUNCH-004", SessionId = null, Ended = null });
        await LinkTo(first, _launch);
        _ = await first.Cards.Link(new BoardCardLinking(_card, BoardCardLinkKind.Session, "claude-code/" + Third), Token);

        var seat = (await first.Seat()).Value;

        Assert.Equal((0L, null), (seat.Generation, seat.Model));
    }

    [Fact]
    public async Task A_choice_with_an_old_seat_number_starts_nothing_and_names_the_new_one()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, waker, asked) = await Ran(w, "codex");
        first.Views.Launches.Add(LostCodex(asked));

        var refused = await waker.Handle(Choose(Second, "antigravity", seat: 0), Token);

        Assert.Equal("SND-WAKE-004", refused.Error.Code);
        Assert.Equal(1L, Assert.Single(refused.Error.Extensions!, static m => string.Equals(m.Key, "generation", StringComparison.Ordinal)).Value.GetInt64());
        Assert.False(Assert.Single(refused.Error.Extensions!, static m => string.Equals(m.Key, "kept", StringComparison.Ordinal)).Value.GetBoolean());
        _ = Assert.Single(await Requests(w));
    }

    [Fact]
    public async Task A_choice_with_the_current_seat_number_starts_the_chosen_agent()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, waker, asked) = await Ran(w, "codex");
        first.Views.Launches.Add(LostCodex(asked));

        var told = await waker.Handle(Choose(Second, "antigravity", seat: 1), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal(("started", 1L), (told.Value.Outcome, told.Value.Generation));   // the new agent has not started its process yet
        Assert.Equal("antigravity", (await Requests(w))[1].Target.Value);
    }

    [Fact]
    public async Task The_same_request_gets_its_answer_again_after_its_own_agent_raised_the_number()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, waker, asked) = await Ran(w, "codex");
        first.Views.Launches.Add(Running(asked) with { Target = AgentId.From("codex") });

        var again = await waker.Handle(Choose(First, "codex", seat: 0), Token);

        Assert.True(again.IsSuccess, again.IsError ? again.Error.Message : null);
        Assert.Equal(1L, again.Value.Generation);
        _ = Assert.Single(await Requests(w));
    }

    // the request is known and its start reached nobody: it is asked again, though another agent raised the number meanwhile
    [Fact]
    public async Task A_known_request_whose_start_failed_is_asked_again_with_its_old_number()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        var ask = Choose(First, "codex") with { Text = Typed };
        _ = await waker.Handle(ask, Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Failed(asked) with { Target = AgentId.From("codex") });
        first.Views.Launches.Add(LostCodex(asked) with { Id = _other });
        await LinkTo(first, _other);

        var again = await waker.Handle(ask, Token);

        Assert.True(again.IsSuccess, again.IsError ? again.Error.Message : null);
        Assert.Equal(2, (await Requests(w)).Count);
    }

    private static async Task LinkTo(Never first, LaunchId launch) =>
        _ = await first.Cards.Link(new BoardCardLinking(_card, BoardCardLinkKind.Session, CardSessionLinks.RefOf(CardAgents.Claude, launch)), Token);

    // an ended agent whose conversation can't go on, so the card offers a choice
    private static LaunchRow LostCodex(ItemOpenRequested asked) =>
        Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, Target = AgentId.From("codex"), SessionId = null };
}
