using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A card's agent can be started or switched with a chosen effort, checked before anything is closed (issue 5696, L24).</summary>
public sealed partial class CardReplyServiceTests
{
    [Fact]
    public async Task Card_start_with_a_chosen_effort_passes_it_to_the_open_request()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);

        var told = await first.Waker().Handle(Wake(First, text: string.Empty) with { Model = "opus", Effort = "high", ExpectSeat = 0 }, Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        var asked = Assert.Single(await Requests(w));
        Assert.Equal(("claude-code", "opus", "high"), (asked.Target.Value, asked.Model, asked.Effort));
    }

    [Fact]
    public async Task Effort_alone_is_a_switch()
    {
        var (w, first, waker, old) = await Owned("claude-code");
        first.Views.Launches[0] = first.Views.Launches[0] with { Model = "sonnet" };
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var told = await waker.Handle(Wake(Second, text: "go on") with { Effort = "high", ExpectSeat = 1 }, Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal([old.Launch], w.Launcher.Stops);
        var next = (await Requests(w))[^1];
        Assert.Equal(("claude-code", "sonnet", "high", old.Launch), (next.Target.Value, next.Model, next.Effort, next.TakesOverFrom));
        Assert.Equal(("started", "new", next.Launch.Value), (told.Value.Outcome, told.Value.Conversation, told.Value.Launch));
    }

    [Fact]
    public async Task Effort_the_model_lacks_is_refused()
    {
        var (w, _, waker, _) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var refused = await waker.Handle(Switch(Second, "codex") with { Model = "gpt-5.4-mini", Effort = "xhigh" }, Token);

        await Unchanged(w, refused, SindriErrors.WakeEffortUnknown.Code, "xhigh");
        Assert.Empty(w.Launcher.Stops);
    }

    [Fact]
    public async Task Effort_with_no_model_checks_against_the_seats_model_and_falls_back_to_the_agents_levels_when_unknown()
    {
        var (w, first, waker, old) = await Owned("codex");
        first.Views.Launches[0] = first.Views.Launches[0] with { Model = "gpt-5.4-mini" };
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var refused = await waker.Handle(Wake(Second, text: "go on") with { Effort = "xhigh", ExpectSeat = 1 }, Token);
        await Unchanged(w, refused, SindriErrors.WakeEffortUnknown.Code, "xhigh");

        first.Views.Launches[0] = first.Views.Launches[0] with { Model = null };
        var allowed = await waker.Handle(Wake(Third, text: "go on") with { Effort = "xhigh", ExpectSeat = 1 }, Token);

        Assert.True(allowed.IsSuccess, allowed.IsError ? allowed.Error.Message : null);
        Assert.Equal([old.Launch], w.Launcher.Stops);
        Assert.Equal(("codex", null, "xhigh"), ((await Requests(w))[^1].Target.Value, (await Requests(w))[^1].Model, (await Requests(w))[^1].Effort));
    }

    [Fact]
    public async Task Effort_on_a_model_with_no_effort_options_is_refused_with_SND_WAKE_015()
    {
        var (w, first, waker, _) = await Owned("claude-code");
        _ = first.Models.With(AgentId.From("codex"), new ModelFacts("gpt-5.2", "GPT-5.2", ModelSource.Discovered, 0));
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var refused = await waker.Handle(Switch(Second, "codex") with { Model = "gpt-5.2", Effort = "high" }, Token);

        await Unchanged(w, refused, SindriErrors.WakeEffortUnknown.Code, "gpt-5.2");
        Assert.Empty(w.Launcher.Stops);
    }

    [Fact]
    public async Task Wake_with_the_same_effort_as_the_live_seat_is_a_normal_wake()
    {
        var (w, first, waker, old) = await Owned("claude-code");
        var started = new LaunchStarted(old.Launch, old.Item, LaunchMode.Open, AgentId.From("claude-code"), SessionId.From(EndedConversation), "sindri",
            new LaunchViewer("none", Label: null, ViewerOutcomeKind.Opened, Code: null, Detail: null), ["tmux"], CatalogSource.Builtin, "sha256:a", Model: "opus")
        { Effort = "high" };
        _ = await w.Ledger.Append(w.Slice.Events.Entry(EventTypes.LaunchStarted, started, "launch.outcome:" + old.Launch.Value, old.Item.Value), w.Slice.Held.Current!, Token);   // why: World.Start holds the lease
        first.Views.Launches[0] = first.Views.Launches[0] with { Model = "opus" };
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var told = await waker.Handle(Wake(Second, text: "go on") with { Effort = "high", ExpectSeat = 1 }, Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal(("same", old.Launch.Value), (told.Value.Conversation, told.Value.Launch));
        Assert.Empty(w.Launcher.Stops);
        _ = Assert.Single(await Requests(w));
    }

    [Theory]
    [InlineData(null, "high", "SND-CLI-003")]
    [InlineData(0L, "-high", "SND-CLI-003")]
    [InlineData(0L, " high", "SND-CLI-003")]
    [InlineData(0L, "high\nlow", "SND-CLI-003")]
    [InlineData(0L, "high\"x", "SND-CLI-003")]
    [InlineData(0L, " ", "SND-CLI-003")]
    [InlineData(3L, "high", "SND-WAKE-004")]
    public async Task A_chosen_effort_needs_a_valid_level_and_the_seat_the_caller_saw(long? seat, string effort, string code)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);

        var refused = await first.Waker().Handle(Wake(First, text: string.Empty) with { Effort = effort, ExpectSeat = seat }, Token);

        Assert.Equal(code, refused.Error.Code);
        Assert.Empty(await Requests(w));
    }

    [Fact]
    public async Task Same_request_id_with_another_effort_is_refused_with_SND_WAKE_005()
    {
        var (w, first, waker, _) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var firstSwitch = await waker.Handle(Wake(Second, text: "go on") with { Effort = "high", ExpectSeat = 1 }, Token);
        Assert.True(firstSwitch.IsSuccess, firstSwitch.IsError ? firstSwitch.Error.Message : null);
        first.Views.Launches.Add(Running((await Requests(w))[^1]) with { Sequence = 5 });

        var repeated = await waker.Handle(Wake(Second, text: "go on") with { Effort = "high", ExpectSeat = 1 }, Token);
        var reused = await waker.Handle(Wake(Second, text: "go on") with { Effort = "low", ExpectSeat = 1 }, Token);

        Assert.Equal((firstSwitch.Value.Outcome, firstSwitch.Value.Launch), (repeated.Value.Outcome, repeated.Value.Launch));
        Assert.Equal("SND-WAKE-005", reused.Error.Code);
    }

    [Fact]
    public async Task Card_switch_background_warning_requires_confirmation_for_the_same_effort()
    {
        var (w, _, waker, old) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        w.Files.Wait(old.Launch, w.Slice.Clock.GetUtcNow());

        var shown = await waker.Handle(Wake(Second, text: "go on") with { Effort = "high", ExpectSeat = 1 }, Token);
        var otherEffort = await waker.Handle(Wake(Third, text: "go on") with { Effort = "low", ExpectSeat = 1 }, Token);

        await Unchanged(w, shown, "SND-WAKE-020", "in the background since");
        Assert.Equal("SND-WAKE-020", otherEffort.Error.Code);
        Assert.Empty(w.Launcher.Stops);

        var confirmed = await waker.Handle(Wake(Fourth, text: "go on") with { Effort = "low", ExpectSeat = 1 }, Token);

        Assert.True(confirmed.IsSuccess, confirmed.IsError ? confirmed.Error.Message : null);
        Assert.Equal([old.Launch], w.Launcher.Stops);
        Assert.Equal("low", (await Requests(w))[^1].Effort);
    }

    [Fact]
    public async Task Card_switch_with_effort_only_leaves_a_workflow_steps_agent_alone()
    {
        var (w, first, waker, _) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        first.Views.Runs.Add(new WorkflowRunRow(WorkflowRunId.From("nightly@3:1"), WorkflowId.From("WF-00000000000000000000000000000001"), 3,
            """{"kind":"manual","payload":{"cardId":"crd-1"}}""", "running", Error: null, KnownInstants.Epoch, EndedAt: null, LastNodeId: null, ItemId: null, Sequence: 1));

        var refused = await waker.Handle(Wake(Second, text: "go on") with { Effort = "high", ExpectSeat = 1 }, Token);

        await Unchanged(w, refused, "SND-WAKE-099", "high");
        Assert.Contains("sindri wf switch", refused.Error.Message, StringComparison.Ordinal);
        Assert.Empty(w.Launcher.Stops);
    }

    [Fact]
    public async Task Card_switch_with_effort_only_refuses_a_starting_agent_and_same_effort_waits()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty) with { Effort = "low", ExpectSeat = 0 }, Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Running(asked) with { State = LaunchState.Requested, RequestedAt = w.Slice.Clock.GetUtcNow() });

        var refused = await waker.Handle(Wake(Second, text: "go on") with { Effort = "high", ExpectSeat = 0 }, Token);
        var same = await waker.Handle(Wake(Third, text: "go on") with { Effort = "low", ExpectSeat = 0 }, Token);

        Assert.Equal("SND-WAKE-020", refused.Error.Code);
        Assert.Contains(CardWaits.Starting, refused.Error.Message, StringComparison.Ordinal);
        Assert.True(same.IsSuccess, same.IsError ? same.Error.Message : null);
        Assert.Equal("queued", same.Value.Outcome);
    }

    [Fact]
    public async Task An_agent_session_cannot_choose_an_effort()
    {
        var (w, _, waker, _) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Session().Build());

        var refused = await waker.Handle(Wake(Second, source: "mate", text: "go on") with { Effort = "high", ExpectSeat = 1 }, Token);

        Assert.Equal("SND-WAKE-012", refused.Error.Code);
        Assert.Empty(w.Launcher.Stops);
        _ = Assert.Single(await Requests(w));
    }

    [Fact]
    public async Task Live_seat_exposes_recorded_effort_from_launch_started()
    {
        var (w, first, _, old) = await Owned("claude-code");
        var started = new LaunchStarted(old.Launch, old.Item, LaunchMode.Open, AgentId.From("claude-code"), SessionId.From(EndedConversation), "sindri",
            new LaunchViewer("none", Label: null, ViewerOutcomeKind.Opened, Code: null, Detail: null), ["tmux"], CatalogSource.Builtin, "sha256:a", Model: "opus")
        { Effort = "high" };
        _ = await w.Ledger.Append(w.Slice.Events.Entry(EventTypes.LaunchStarted, started, "launch.outcome:" + old.Launch.Value, old.Item.Value), w.Slice.Held.Current!, Token);   // why: World.Start holds the lease

        var seat = (await first.Seat()).Value;

        Assert.Equal("high", seat.Effort);
    }

    [Fact]
    public async Task Card_wake_of_an_ended_agent_with_another_effort_switches()
    {
        var (w, first, waker, old) = await Owned("claude-code");
        var started = new LaunchStarted(old.Launch, old.Item, LaunchMode.Open, AgentId.From("claude-code"), SessionId.From(EndedConversation), "sindri",
            new LaunchViewer("none", Label: null, ViewerOutcomeKind.Opened, Code: null, Detail: null), ["tmux"], CatalogSource.Builtin, "sha256:a", Model: "sonnet")
        { Effort = "low" };
        _ = await w.Ledger.Append(w.Slice.Events.Entry(EventTypes.LaunchStarted, started, "launch.outcome:" + old.Launch.Value, old.Item.Value), w.Slice.Held.Current!, Token);   // why: World.Start holds the lease
        first.Views.Launches[0] = first.Views.Launches[0] with { Model = "sonnet", Ended = new LaunchEnd(SessionEndReason.Exit, 0, w.Slice.Clock.GetUtcNow()) };
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var switched = await waker.Handle(Wake(Second, text: "go on") with { Effort = "high", ExpectSeat = 1 }, Token);

        Assert.True(switched.IsSuccess, switched.IsError ? switched.Error.Message : null);
        var next = (await Requests(w))[^1];
        Assert.Equal(("started", LaunchMode.Open, "sonnet", "high", old.Launch), (switched.Value.Outcome, next.Mode, next.Model, next.Effort, next.TakesOverFrom));
    }

    [Fact]
    public async Task Card_wake_of_an_ended_agent_with_the_same_effort_resumes_instead_of_switching()
    {
        var (w, first, waker, old) = await Owned("claude-code");
        var started = new LaunchStarted(old.Launch, old.Item, LaunchMode.Open, AgentId.From("claude-code"), SessionId.From(EndedConversation), "sindri",
            new LaunchViewer("none", Label: null, ViewerOutcomeKind.Opened, Code: null, Detail: null), ["tmux"], CatalogSource.Builtin, "sha256:a", Model: "sonnet")
        { Effort = "low" };
        _ = await w.Ledger.Append(w.Slice.Events.Entry(EventTypes.LaunchStarted, started, "launch.outcome:" + old.Launch.Value, old.Item.Value), w.Slice.Held.Current!, Token);   // why: World.Start holds the lease
        first.Views.Launches[0] = first.Views.Launches[0] with { Model = "sonnet", Ended = new LaunchEnd(SessionEndReason.Exit, 0, w.Slice.Clock.GetUtcNow()) };
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var resumed = await waker.Handle(Wake(Second, text: string.Empty) with { Effort = "low", ExpectSeat = 1 }, Token);

        Assert.True(resumed.IsSuccess, resumed.IsError ? resumed.Error.Message : null);
        var next = (await Requests(w))[^1];
        Assert.Equal(("resumed", LaunchMode.Resume, old.Launch), (resumed.Value.Outcome, next.Mode, next.Resumes));
    }

    [Fact]
    public async Task Switching_to_another_agent_with_effort_and_no_model_checks_the_new_agents_levels_and_clears_old_model()
    {
        var (w, first, waker, old) = await Owned("claude-code");
        first.Views.Launches[0] = first.Views.Launches[0] with { Model = "sonnet" };
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var refused = await waker.Handle(Switch(Second, "codex") with { Effort = "max" }, Token);
        await Unchanged(w, refused, SindriErrors.WakeEffortUnknown.Code, "max");

        var switched = await waker.Handle(Switch(Third, "codex") with { Effort = "xhigh" }, Token);

        Assert.True(switched.IsSuccess, switched.IsError ? switched.Error.Message : null);
        Assert.Equal([old.Launch], w.Launcher.Stops);
        var next = (await Requests(w))[^1];
        Assert.Equal(("codex", null, "xhigh", old.Launch), (next.Target.Value, next.Model, next.Effort, next.TakesOverFrom));
    }

    [Fact]
    public async Task Switching_model_alone_on_a_seat_with_effort_does_not_carry_over_the_old_effort()
    {
        var (w, first, waker, old) = await Owned("codex");
        var started = new LaunchStarted(old.Launch, old.Item, LaunchMode.Open, AgentId.From("codex"), SessionId.From(EndedConversation), "sindri",
            new LaunchViewer("none", Label: null, ViewerOutcomeKind.Opened, Code: null, Detail: null), ["tmux"], CatalogSource.Builtin, "sha256:a", Model: "gpt-5.4")
        { Effort = "xhigh" };
        _ = await w.Ledger.Append(w.Slice.Events.Entry(EventTypes.LaunchStarted, started, "launch.outcome:" + old.Launch.Value, old.Item.Value), w.Slice.Held.Current!, Token);   // why: World.Start holds the lease
        first.Views.Launches[0] = first.Views.Launches[0] with { Model = "gpt-5.4" };
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var switched = await waker.Handle(Wake(Second, text: "go on") with { Model = "gpt-5.4-mini", ExpectSeat = 1 }, Token);

        Assert.True(switched.IsSuccess, switched.IsError ? switched.Error.Message : null);
        var next = (await Requests(w))[^1];
        Assert.Equal(("codex", "gpt-5.4-mini", null, old.Launch), (next.Target.Value, next.Model, next.Effort, next.TakesOverFrom));
    }

    [Fact]
    public async Task Effort_with_no_model_on_codex_when_model_list_cannot_be_read_is_refused_and_keeps_old_agent()
    {
        var (w, first, waker, _) = await Owned("codex");
        _ = first.Models.With(AgentId.From("codex"));
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var refused = await waker.Handle(Wake(Second, text: "go on") with { Effort = "high", ExpectSeat = 1 }, Token);

        Assert.Equal(SindriErrors.ModelListUnavailable.Code, refused.Error.Code);
        Assert.Empty(w.Launcher.Stops);
        _ = Assert.Single(await Requests(w));
    }
}
