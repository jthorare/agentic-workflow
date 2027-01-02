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

/// <summary>A card's agent can be started or switched with a chosen model, checked before anything is closed (issue 5696, L24).</summary>
public sealed partial class CardReplyServiceTests
{
    [Fact]
    public async Task Card_start_with_a_chosen_model_passes_it_to_the_open_request()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);

        var told = await first.Waker().Handle(Wake(First, text: string.Empty) with { Model = "opus", ExpectSeat = 0 }, Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        var asked = Assert.Single(await Requests(w));
        Assert.Equal(("claude-code", "opus"), (asked.Target.Value, asked.Model));
    }

    [Fact]
    public async Task Card_switch_with_a_chosen_model_and_agent_passes_both_on()
    {
        var (w, _, waker, old) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var told = await waker.Handle(Switch(Second, "codex") with { Model = "gpt-5.4" }, Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal([old.Launch], w.Launcher.Stops);
        var next = (await Requests(w))[^1];
        Assert.Equal(("codex", "gpt-5.4", old.Launch), (next.Target.Value, next.Model, next.TakesOverFrom));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("claude-code")]
    public async Task Card_switch_to_another_model_on_the_same_agent_switches_in_the_same_worktree(string? provider)
    {
        var (w, first, waker, old) = await Owned("claude-code");
        first.Views.Launches[0] = first.Views.Launches[0] with { Model = "sonnet" };
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var told = await waker.Handle(Wake(Second, text: "go on") with { Provider = provider, Model = "opus", ExpectSeat = 1 }, Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal([old.Launch], w.Launcher.Stops);
        var next = (await Requests(w))[^1];
        Assert.Equal(("claude-code", "opus", old.Launch), (next.Target.Value, next.Model, next.TakesOverFrom));
        Assert.Equal(("started", "new", next.Launch.Value), (told.Value.Outcome, told.Value.Conversation, told.Value.Launch));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("claude-code")]
    public async Task Card_wake_with_the_same_model_that_already_sits_on_the_seat_is_a_normal_wake(string? provider)
    {
        var (w, first, waker, old) = await Owned("claude-code");
        first.Views.Launches[0] = first.Views.Launches[0] with { Model = "opus" };
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var told = await waker.Handle(Wake(Second, text: "go on") with { Provider = provider, Model = "opus", ExpectSeat = 1 }, Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal(("same", old.Launch.Value), (told.Value.Conversation, told.Value.Launch));
        Assert.Empty(w.Launcher.Stops);
        _ = Assert.Single(await Requests(w));
    }

    [Fact]
    public async Task Card_switch_with_an_unknown_model_is_refused_and_keeps_the_old_agent()
    {
        var (w, _, waker, _) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var refused = await waker.Handle(Switch(Second, "codex") with { Model = "not-a-model" }, Token);

        await Unchanged(w, refused, SindriErrors.InvalidInput.Code, "not-a-model");
        Assert.Empty(w.Launcher.Stops);
    }

    [Fact]
    public async Task Card_switch_when_the_model_list_cannot_be_read_is_refused_and_keeps_the_old_agent()
    {
        var (w, first, waker, _) = await Owned("claude-code");
        _ = first.Models.With(AgentId.From("codex"));
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var refused = await waker.Handle(Switch(Second, "codex") with { Model = "gpt-5.4" }, Token);

        Assert.True(refused.IsError);
        Assert.Equal(SindriErrors.ModelListUnavailable.Code, refused.Error.Code);
        Assert.Contains("model list", refused.Error.Message, StringComparison.Ordinal);
        Assert.Null(Kept(refused.Error));
        Assert.Empty(w.Launcher.Stops);
        _ = Assert.Single(await Requests(w));
        Assert.Null((await w.Wakes.Find(Second, Token)).Value);
        Assert.DoesNotContain(await Details(w), static d => string.Equals(d.Agent, "codex", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Card_start_with_an_unknown_model_starts_nothing()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);

        var refused = await first.Waker().Handle(Wake(First, text: string.Empty) with { Model = "not-a-model", ExpectSeat = 0 }, Token);

        Assert.Equal(SindriErrors.InvalidInput.Code, refused.Error.Code);
        Assert.Empty(await Requests(w));
        Assert.Null((await w.Wakes.Find(First, Token)).Value);
    }

    [Theory]
    [InlineData(null, "opus", "SND-CLI-003")]
    [InlineData(0L, "-bad", "SND-CLI-003")]
    [InlineData(0L, " -bad", "SND-CLI-003")]
    [InlineData(0L, " ", "SND-CLI-003")]
    [InlineData(3L, "opus", "SND-WAKE-004")]
    public async Task A_chosen_model_needs_a_valid_id_and_the_seat_the_caller_saw(long? seat, string model, string code)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);

        var refused = await first.Waker().Handle(Wake(First, text: string.Empty) with { Model = model, ExpectSeat = seat }, Token);

        Assert.Equal(code, refused.Error.Code);
        Assert.Empty(await Requests(w));
    }

    [Fact]
    public async Task Same_request_id_with_another_model_is_refused_and_attachments_stay_unbuilt()
    {
        var (w, first, waker, _) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var firstSwitch = await waker.Handle(Wake(Second, text: "go on") with { Model = "opus", ExpectSeat = 1 }, Token);
        Assert.True(firstSwitch.IsSuccess, firstSwitch.IsError ? firstSwitch.Error.Message : null);
        first.Views.Launches.Add(Running((await Requests(w))[^1]) with { Model = "opus", Sequence = 5 });

        var repeated = await waker.Handle(Wake(Second, text: "go on") with { Model = "opus", ExpectSeat = 1 }, Token);
        var reused = await waker.Handle(Wake(Second, text: "go on") with { Model = "haiku", ExpectSeat = 1 }, Token);
        var attachments = await waker.Handle(Wake(Third, text: "go on") with { Attachments = ["att-1"] }, Token);

        Assert.Equal((firstSwitch.Value.Outcome, firstSwitch.Value.Launch), (repeated.Value.Outcome, repeated.Value.Launch));
        Assert.Equal("SND-WAKE-005", reused.Error.Code);
        Assert.Equal("SND-WAKE-099", attachments.Error.Code);
    }

    [Fact]
    public async Task Card_switch_background_warning_requires_confirmation_for_the_same_model()
    {
        var (w, _, waker, old) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        w.Files.Wait(old.Launch, w.Slice.Clock.GetUtcNow());

        var shown = await waker.Handle(Wake(Second, text: "go on") with { Model = "opus", ExpectSeat = 1 }, Token);
        var otherModel = await waker.Handle(Wake(Third, text: "go on") with { Model = "haiku", ExpectSeat = 1 }, Token);

        await Unchanged(w, shown, "SND-WAKE-020", "in the background since");
        Assert.Equal("SND-WAKE-020", otherModel.Error.Code);
        Assert.Empty(w.Launcher.Stops);

        var confirmed = await waker.Handle(Wake(Fourth, text: "go on") with { Model = "haiku", ExpectSeat = 1 }, Token);

        Assert.True(confirmed.IsSuccess, confirmed.IsError ? confirmed.Error.Message : null);
        Assert.Equal([old.Launch], w.Launcher.Stops);
        Assert.Equal("haiku", (await Requests(w))[^1].Model);
    }

    [Fact]
    public async Task Card_switch_with_model_only_leaves_a_workflow_steps_agent_alone()
    {
        var (w, first, waker, _) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        first.Views.Runs.Add(new WorkflowRunRow(WorkflowRunId.From("nightly@3:1"), WorkflowId.From("WF-00000000000000000000000000000001"), 3,
            """{"kind":"manual","payload":{"cardId":"crd-1"}}""", "running", Error: null, KnownInstants.Epoch, EndedAt: null, LastNodeId: null, ItemId: null, Sequence: 1));

        var refused = await waker.Handle(Wake(Second, text: "go on") with { Model = "opus", ExpectSeat = 1 }, Token);

        await Unchanged(w, refused, "SND-WAKE-099", "opus");
        Assert.Contains("sindri wf switch", refused.Error.Message, StringComparison.Ordinal);
        Assert.Empty(w.Launcher.Stops);
    }

    [Fact]
    public async Task Card_switch_with_model_only_refuses_a_starting_agent_and_same_model_waits()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: string.Empty) with { Model = "sonnet", ExpectSeat = 0 }, Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Running(asked) with { State = LaunchState.Requested, RequestedAt = w.Slice.Clock.GetUtcNow(), Model = "sonnet" });

        var refused = await waker.Handle(Wake(Second, text: "go on") with { Model = "opus", ExpectSeat = 0 }, Token);
        var same = await waker.Handle(Wake(Third, text: "go on") with { Model = "sonnet", ExpectSeat = 0 }, Token);

        Assert.Equal("SND-WAKE-020", refused.Error.Code);
        Assert.Contains(CardWaits.Starting, refused.Error.Message, StringComparison.Ordinal);
        Assert.True(same.IsSuccess, same.IsError ? same.Error.Message : null);
        Assert.Equal("queued", same.Value.Outcome);
    }

    [Fact]
    public async Task Card_switch_with_model_only_keeps_the_running_agent_over_the_cards_default()
    {
        var (w, first, waker, old) = await Owned("codex");
        first.Cards.Card = first.Cards.Card with { Agent = null };
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var switched = await waker.Handle(Wake(Second, text: "go on") with { Model = "gpt-5.4", ExpectSeat = 1 }, Token);

        Assert.True(switched.IsSuccess, switched.IsError ? switched.Error.Message : null);
        var next = (await Requests(w))[^1];
        Assert.Equal(("codex", "gpt-5.4", old.Launch), (next.Target.Value, next.Model, next.TakesOverFrom));
    }

    [Fact]
    public async Task Card_switch_of_an_ended_agent_with_another_model_switches_and_same_model_resumes()
    {
        var (w, first, waker, old) = await Owned("claude-code");
        first.Views.Launches[0] = first.Views.Launches[0] with { Model = "sonnet", Ended = new LaunchEnd(SessionEndReason.Exit, 0, w.Slice.Clock.GetUtcNow()) };
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var switched = await waker.Handle(Wake(Second, text: "go on") with { Model = "opus", ExpectSeat = 1 }, Token);

        Assert.True(switched.IsSuccess, switched.IsError ? switched.Error.Message : null);
        var next = (await Requests(w))[^1];
        Assert.Equal(("started", LaunchMode.Open, "opus", old.Launch), (switched.Value.Outcome, next.Mode, next.Model, next.TakesOverFrom));
    }

    [Fact]
    public async Task Card_wake_of_an_ended_agent_with_the_same_model_resumes_instead_of_switching()
    {
        var (w, first, waker, old) = await Owned("claude-code");
        first.Views.Launches[0] = first.Views.Launches[0] with { Model = "sonnet", Ended = new LaunchEnd(SessionEndReason.Exit, 0, w.Slice.Clock.GetUtcNow()) };
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var resumed = await waker.Handle(Wake(Second, text: string.Empty) with { Model = "sonnet", ExpectSeat = 1 }, Token);

        Assert.True(resumed.IsSuccess, resumed.IsError ? resumed.Error.Message : null);
        var next = (await Requests(w))[^1];
        Assert.Equal(("resumed", LaunchMode.Resume, old.Launch), (resumed.Value.Outcome, next.Mode, next.Resumes));
    }

    [Fact]
    public async Task An_agent_session_cannot_choose_a_model()
    {
        var (w, _, waker, _) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Session().Build());

        var refused = await waker.Handle(Wake(Second, source: "mate", text: "go on") with { Model = "opus", ExpectSeat = 1 }, Token);

        Assert.Equal("SND-WAKE-012", refused.Error.Code);
        Assert.Empty(w.Launcher.Stops);
        _ = Assert.Single(await Requests(w));
    }
}
