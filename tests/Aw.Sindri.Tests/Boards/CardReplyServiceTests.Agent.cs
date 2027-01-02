using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.Launching;
using Aw.Sindri.Features.WakeCardAgent;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A person chooses the agent of a card (issue 6916). No choice is Claude Code, and no other agent is ever taken without saying so.</summary>
public sealed partial class CardReplyServiceTests
{
    private static WakeCardAgentRequest Choose(string id, string agent, long? seat = 0) => Wake(id, text: string.Empty) with { Provider = agent, ExpectSeat = seat };

    [Fact]
    public async Task Start_with_a_chosen_agent_starts_it_and_keeps_it_on_the_card()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);

        var told = await first.Waker().Handle(Choose(First, "codex"), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal("codex", Assert.Single(await Requests(w)).Target.Value);
        var kept = Assert.Single(await Details(w));
        Assert.Equal(("codex", null), (kept.Agent, kept.Model));
    }

    [Fact]
    public async Task Start_without_a_choice_starts_the_agent_the_card_keeps()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        first.Cards.Card = first.Cards.Card with { Agent = "codex" };

        var told = await first.Waker().Handle(Wake(First, text: string.Empty), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal("codex", Assert.Single(await Requests(w)).Target.Value);
        Assert.Empty(await Details(w));
    }

    [Fact]
    public async Task An_agent_with_no_system_prompt_gets_its_instructions_in_the_first_message()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);

        _ = await first.Waker().Handle(Choose(First, "codex"), Token);

        var asked = Assert.Single(await Requests(w));
        Assert.NotEmpty(asked.Brief!);
        Assert.Equal(2, LaunchPlans.Opening(asked)!.Split(asked.Brief!).Length);   // once: the text splits in two around it
        Assert.Equal(asked.Say, LaunchPlans.Opening(asked with { CardFile = "card" }));   // beside a card file the first message goes alone
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_reply_to_an_agent_that_reports_no_turn_end_is_refused_and_types_nothing(bool mayWait)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        w.Views.Target = AgentId.From("codex");
        w.Files.Start(_launch);

        var told = await w.Reply(First, Line, mayWait ? _queued : null);

        Assert.Empty(w.Terminal.Sent);
        Assert.True(told.IsError);
        Assert.Contains("in its terminal", told.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_choice_is_on_the_card_when_a_start_stops_after_the_message_was_kept()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        first.Cards.Stops = true;

        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () => await first.Waker().Handle(Choose(First, "codex"), Token));

        Assert.Equal("codex", Assert.Single(await Details(w)).Agent);
    }

    [Theory]
    [InlineData(false, true, "Codex is not installed")]
    [InlineData(true, false, "Codex is not signed in")]
    public async Task A_missing_agent_of_the_card_starts_nothing_and_no_other_agent(bool installed, bool signedIn, string says)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        (first.Checks.Installed, first.Checks.SignedIn) = (installed, signedIn);

        var refused = await first.Waker().Handle(Choose(First, "codex"), Token);

        Assert.Equal("SND-WAKE-009", refused.Error.Code);
        Assert.Contains(says, refused.Error.Message, StringComparison.Ordinal);
        Assert.Empty(await Requests(w));
        Assert.Empty(await Details(w));
    }

    [Theory]
    [InlineData(null, "SND-CLI-003")]
    [InlineData(3L, "SND-WAKE-004")]
    public async Task A_choice_needs_the_seat_the_caller_saw(long? seat, string code)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);

        var refused = await first.Waker().Handle(Choose(First, "codex", seat), Token);

        Assert.Equal(code, refused.Error.Code);
        Assert.Empty(await Requests(w));
    }

    [Fact]
    public async Task Resume_keeps_the_conversations_agent_when_the_card_says_another()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, waker, asked) = await Ran(w, "codex");
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, Target = AgentId.From("codex") });
        first.Cards.Card = first.Cards.Card with { Agent = "claude-code" };

        var again = await waker.Handle(Wake(Second, text: string.Empty), Token);

        Assert.True(again.IsSuccess, again.IsError ? again.Error.Message : null);
        var resumed = (await Requests(w))[1];
        Assert.Equal((LaunchMode.Resume, "codex"), (resumed.Mode, resumed.Target.Value));
    }

    [Fact]
    public async Task No_agent_of_another_kind_starts_by_itself_after_one_that_cannot_be_resumed()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, waker, asked) = await Ran(w, "codex");
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, Target = AgentId.From("codex"), SessionId = null });
        first.Cards.Card = first.Cards.Card with { Agent = null };

        var seat = (await first.Seat()).Value;
        Assert.Equal(("none", "SND-WAKE-099"), (seat.Route, seat.Refusal!.Code));
        Assert.Null(seat.Choices);

        var refused = await waker.Handle(Wake(Second, text: string.Empty), Token);

        Assert.Equal("SND-WAKE-099", refused.Error.Code);
        _ = Assert.Single(await Requests(w));
    }

    [Fact]
    public async Task The_same_kind_starts_new_after_a_conversation_that_cannot_be_resumed()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, waker, asked) = await Ran(w, "codex");
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, Target = AgentId.From("codex"), SessionId = null });
        first.Cards.Card = first.Cards.Card with { Agent = "codex" };

        _ = await waker.Handle(Wake(Second, text: string.Empty), Token);

        Assert.Equal("codex", (await Requests(w))[1].Target.Value);
    }

    [Fact]
    public async Task A_card_without_an_override_starts_new_for_the_profiles_default_after_an_unresumable_launch()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w, agent: AgentId.From("codex"));
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        Assert.Equal("codex", asked.Target.Value);
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, Target = AgentId.From("codex"), SessionId = null });

        var again = await waker.Handle(Wake(Second, text: string.Empty), Token);

        Assert.True(again.IsSuccess, again.IsError ? again.Error.Message : null);
        Assert.Equal("codex", (await Requests(w))[1].Target.Value);
    }

    [Fact]
    public async Task Changing_workflow_agent_target_keeps_start_and_picker_available_on_an_unresumable_default_card()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, ChosenBy = "default", Target = AgentId.From("claude-code"), SessionId = null });

        var updated = w.Slice.Profiles.Live.Value with { Profile = w.Slice.Profiles.Live.Value.Profile with { Workflow = new WorkflowSettings(Agent: new WorkflowAgentSettings(Target: AgentId.From("codex"))) } };
        _ = await w.Slice.Profiles.Save(updated, Token);

        var seat = (await first.Seat()).Value;
        Assert.Equal(("wake", "ended"), (seat.Route, seat.State));
        Assert.Equal("codex", Assert.Single(seat.Choices!, static c => c.Picked).Id.Value);

        var nonPress = await waker.Handle(Wake(Second, text: Typed), Token);
        Assert.True(nonPress.IsError);
        Assert.Equal("SND-WAKE-099", nonPress.Error.Code);
        _ = Assert.Single(await Requests(w));

        var again = await waker.Handle(Wake(Third, text: string.Empty), Token);
        Assert.True(again.IsSuccess, again.IsError ? again.Error.Message : null);
        Assert.Equal("codex", (await Requests(w))[1].Target.Value);
    }

    [Fact]
    public async Task Start_launches_a_pinned_card_agent_after_an_unresumable_launch_while_non_press_wake_stays_blocked()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, ChosenBy = "default", Target = AgentId.From("claude-code"), SessionId = null });
        first.Cards.Card = first.Cards.Card with { Agent = "codex" };

        var seat = (await first.Seat()).Value;
        Assert.Equal(("wake", "ended", null), (seat.Route, seat.State, seat.Refusal));
        Assert.Equal("codex", Assert.Single(seat.Choices!, static c => c.Picked).Id.Value);

        var nonPress = await waker.Handle(Wake(Second, text: Typed), Token);
        Assert.True(nonPress.IsError);
        Assert.Equal("SND-WAKE-099", nonPress.Error.Code);
        _ = Assert.Single(await Requests(w));

        var again = await waker.Handle(Wake(Third, text: string.Empty), Token);
        Assert.True(again.IsSuccess, again.IsError ? again.Error.Message : null);
        Assert.Equal("codex", (await Requests(w))[1].Target.Value);
    }

    [Fact]
    public async Task Lost_conversation_of_a_default_launch_keeps_start_and_picker_aligned_after_profile_target_changes()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, ChosenBy = "default", Target = AgentId.From("claude-code") });
        _ = await waker.Handle(Wake(Second, text: string.Empty), Token);
        var resumed = (await Requests(w))[1];
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = resumed.Launch, Item = resumed.Item, Mode = LaunchMode.Resume, State = LaunchState.Failed, Code = SindriErrors.LaunchNoSession.Code, SessionId = null, Ended = null, Sequence = 2 });

        var updated = w.Slice.Profiles.Live.Value with { Profile = w.Slice.Profiles.Live.Value.Profile with { Workflow = new WorkflowSettings(Agent: new WorkflowAgentSettings(Target: AgentId.From("codex"))) } };
        _ = await w.Slice.Profiles.Save(updated, Token);

        var seat = (await first.Seat()).Value;
        Assert.Equal(("wake", "ended", false), (seat.Route, seat.State, seat.Resumable));
        Assert.Equal("codex", Assert.Single(seat.Choices!, static c => c.Picked).Id.Value);

        var again = await waker.Handle(Wake(Third, text: string.Empty), Token);
        Assert.True(again.IsSuccess, again.IsError ? again.Error.Message : null);
        Assert.Equal("codex", (await Requests(w))[2].Target.Value);
    }

    [Theory]
    [InlineData("click", "codex", "none", "SND-WAKE-099")]
    [InlineData("default", "claude-code", "wake", null)]
    public async Task An_invalid_profile_fails_closed_on_replacement_start_while_keeping_the_seat_readable(string chosenBy, string previousAgent, string expectedRoute, string? expectedRefusal)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, waker, asked) = await Ran(w, previousAgent);
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, ChosenBy = chosenBy, Target = AgentId.From(previousAgent), SessionId = null });
        first.Cards.Card = first.Cards.Card with { Agent = null };

        w.Slice.Profiles.Live = SindriErrors.ProfileInvalid.With("bad yaml");

        var seat = (await first.Seat()).Value;
        Assert.Equal((expectedRoute, expectedRefusal), (seat.Route, seat.Refusal?.Code));
        if (string.Equals(expectedRoute, "wake", StringComparison.Ordinal))
        {
            Assert.Equal("claude-code", Assert.Single(seat.Choices!, static c => c.Picked).Id.Value);
        }
        else
        {
            Assert.Null(seat.Choices);
        }

        var failed = await waker.Handle(Wake(Second, text: string.Empty), Token);
        Assert.True(failed.IsError);
        Assert.Equal("SND-PROFILE-002", failed.Error.Code);
        _ = Assert.Single(await Requests(w));
    }

    [Fact]
    public async Task A_chosen_agent_starts_new_when_the_old_conversation_cannot_be_resumed()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, waker, asked) = await Ran(w, "codex");
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, Target = AgentId.From("codex"), SessionId = null });

        var told = await waker.Handle(Choose(Second, "antigravity", seat: 1), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal("antigravity", (await Requests(w))[1].Target.Value);
    }

    [Fact]
    public async Task Only_a_person_chooses_the_agent()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Session().Build());
        var first = await Never.Start(w);

        var refused = await first.Waker().Handle(Choose(First, "codex") with { Source = "mate" }, Token);

        Assert.Equal("SND-WAKE-012", refused.Error.Code);
        Assert.Contains("Only the owner or the paired phone", refused.Error.Message, StringComparison.Ordinal);
        Assert.Empty(await Requests(w));
        Assert.Empty(await Details(w));
    }

    [Theory]
    [InlineData(false, "codex", true)]
    [InlineData(false, "antigravity", true)]
    [InlineData(false, "claude-code", false)]
    [InlineData(true, "codex", false)]
    [InlineData(false, null, false)]
    public void Only_another_agent_without_turn_reports_gets_nothing_typed(bool reports, string? agent, bool only) =>
        Assert.Equal(only, CardAgents.OnlyInTerminal(reports, agent));

    [Fact]
    public async Task A_message_to_an_agent_that_reports_no_turn_end_is_never_typed()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, waker, asked) = await Ran(w, "codex");
        first.Views.Launches.Add(Running(asked) with { Target = AgentId.From("codex") });
        w.Files.Start(asked.Launch);

        var told = await waker.Handle(Wake(Second, text: Typed), Token);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal("queued", told.Value.Outcome);
        Assert.Empty(w.Terminal.Sent);
        Assert.Contains("in its terminal", Assert.Single((await first.Seat()).Value.Waiting).Note, StringComparison.Ordinal);
    }

    // a card whose first agent of one kind was asked for
    private static async Task<(Never Card, WakeCardAgentService Waker, ItemOpenRequested Asked)> Ran(World w, string agent)
    {
        var first = await Never.Start(w);
        var waker = first.Waker();
        var told = await waker.Handle(Choose(First, agent), Token);
        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        return (first, waker, Assert.Single(await Requests(w)));
    }

    private static async Task<IReadOnlyList<BoardCardDetailsSet>> Details(World w) =>
    [
        .. (await w.Ledger.ReadAfter(0, 1000, Token)).Value
            .Where(static e => string.Equals(e.Envelope.Type, EventTypes.BoardCardDetailsSet, StringComparison.Ordinal))
            .Select(e => w.Slice.Events.Payload<BoardCardDetailsSet>(e).Value),
    ];
}
