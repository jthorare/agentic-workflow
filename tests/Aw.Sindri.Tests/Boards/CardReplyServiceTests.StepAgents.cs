using System.Text.Json.Nodes;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.CreateItem;

namespace Aw.Sindri.Tests.Boards;

/// <summary>What brings back a card's ended workflow step, for each agent a step can run in (issue 5696).</summary>
public sealed partial class CardReplyServiceTests
{
    [Theory]
    [InlineData("claude-code")]
    [InlineData("codex")]
    [InlineData("antigravity")]
    public async Task A_press_resumes_the_conversation_of_an_ended_step(string agent)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, step) = await EndedStep(w, agent, "run_agent");

        var pressed = await first.Waker().Handle(Wake(First, text: string.Empty), Token);

        Assert.True(pressed.IsSuccess, pressed.IsError ? pressed.Error.Message : null);
        var asked = Assert.Single(await Requests(w));
        Assert.Equal((LaunchMode.Resume, agent, step), (asked.Mode, asked.Target.Value, asked.Resumes));
    }

    // why: only Claude Code reports each turn's end, so another agent comes back by a person's press alone (issue 6916)
    [Theory]
    [InlineData("codex", "This Codex agent has ended.")]
    [InlineData("antigravity", "This Antigravity agent has ended.")]
    public async Task A_message_to_an_ended_step_is_kept_and_says_that_resume_brings_it_back(string agent, string says)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, _) = await EndedStep(w, agent, "run_agent");

        var told = await first.Waker().Handle(Wake(First, text: Typed), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.StartsWith(says, told.Value.Note, StringComparison.Ordinal);
        Assert.Contains("when you press Resume", told.Value.Note, StringComparison.Ordinal);
        Assert.Contains("write your message in its terminal", told.Value.Note, StringComparison.Ordinal);   // why: nothing is typed into it after the resume either
        Assert.DoesNotContain("can't come back", told.Value.Note, StringComparison.Ordinal);
        Assert.Empty(await Requests(w));
        Assert.Equal(CardWakeState.Waiting, (await w.Wakes.Find(First, Token)).Value!.State);
        Assert.True((await first.Seat()).Value.Resumable);
    }

    // why: a skill step's settings can't be built again, so its conversation has no way back and a new agent takes the work over
    [Theory]
    [InlineData("claude-code")]
    [InlineData("codex")]
    [InlineData("antigravity")]
    public async Task A_press_hands_an_ended_skill_step_to_a_new_agent_with_the_waiting_message(string agent)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, _) = await EndedStep(w, agent, "run_skill");

        var told = await first.Waker().Handle(Wake(First, text: Typed), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Contains("Press Start to give it to a new agent", told.Value.Note, StringComparison.Ordinal);
        Assert.Empty(await Requests(w));
        var seat = (await first.Seat()).Value;
        Assert.Equal(("ended", "wake", false), (seat.State, seat.Route, seat.Resumable));
        Assert.Equal(told.Value.Note, Assert.Single(seat.Waiting).Note);

        var pressed = await first.Waker().Handle(Wake(Second, text: string.Empty), Token);

        Assert.True(pressed.IsSuccess, pressed.IsError ? pressed.Error.Message : null);
        var asked = Assert.Single(await Requests(w));
        Assert.Equal((LaunchMode.Open, null), (asked.Mode, asked.Resumes));
        Assert.Contains(Typed, asked.Say, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nobody_but_a_person_hands_an_ended_skill_step_to_a_new_agent()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, _) = await EndedStep(w, "codex", "run_skill");

        _ = await first.Waker().Handle(Wake(First, "mate", string.Empty), Token);
        _ = await first.Waker().Handle(Wake(Second, "mate"), Token);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.Empty(await Requests(w));
    }

    // why: a conversation is given up only when its step is known to be gone; a database that is busy now can be read later
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Only_a_run_that_is_gone_ends_a_steps_conversation_for_good(bool unreadable, bool forGood)
    {
        var slice = (await World.Start(_home.Path)).Slice;
        var row = Step(_runLaunch, sequence: 1) with { Target = AgentId.From("codex") };
        var runs = new SetItemFailingRunStore(new InMemoryWorkflowRunStore(slice.Clock)) { Unreadable = unreadable };

        var held = await CardResumeGate.Holds(new CardResumeGate(new Launches(row), slice.Profiles, runs, new InMemoryWorkflowStore(slice.Clock), new FakeRepoCheckouts()), row, pressed: true, Token);

        Assert.True(held.IsSuccess, held.IsError ? held.Error.Message : null);
        Assert.Equal(forGood, held.Value?.ForGood);
    }

    // why: "comes back by itself" is a promise only Claude Code keeps
    [Theory]
    [InlineData("claude-code", "put it back and the agent comes back by itself")]
    [InlineData("codex", "put it back and press Resume again")]
    [InlineData("antigravity", "put it back and press Resume again")]
    public async Task A_missing_folder_says_what_brings_this_agent_back(string agent, string says)
    {
        var w = await World.Start(_home.Path);
        await Repos(w, "app");
        var workflows = new InMemoryWorkflowStore(w.Slice.Clock);
        var runs = new InMemoryWorkflowRunStore(w.Slice.Clock);
        await Recorded(workflows, runs, new JsonObject { ["repo"] = "app", ["prompt"] = "go" });
        var row = Step(_runLaunch, sequence: 1) with { Target = AgentId.From(agent), Repo = RepoName.From("app") };
        var folders = new FakeRepoCheckouts().Reaching("/src/app", FolderReach.Gone);

        var held = await CardResumeGate.Holds(new CardResumeGate(new Launches(row), w.Slice.Profiles, runs, workflows, folders), row, pressed: true, Token);

        Assert.Contains(says, held.Value?.Note, StringComparison.Ordinal);
    }

    // why: a missing folder must not mask that a run_skill step can never come back
    [Theory]
    [InlineData("claude-code")]
    [InlineData("codex")]
    public async Task A_missing_folder_does_not_hide_that_an_ended_skill_step_never_comes_back(string agent)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, _) = await EndedStep(w, agent, "run_skill");
        _ = w.Folders.Reaching("/src/app", FolderReach.Gone);
        _ = first.Waker();

        var seat = (await first.Seat()).Value;

        Assert.False(seat.Resumable);
    }

    // why: a transient store error must keep Resumable = true and refuse Start (including with a chosen agent) rather than replacing the step's conversation
    [Fact]
    public async Task An_unreadable_run_store_never_hands_a_step_to_a_new_agent()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, _) = await EndedStep(w, "codex", "run_agent");
        first.StepRunStore = new SetItemFailingRunStore(new InMemoryWorkflowRunStore(w.Slice.Clock)) { Unreadable = true };
        var waker = first.Waker();

        var seat = await first.Seat();
        Assert.True(seat.IsSuccess, seat.IsError ? seat.Error.Message : null);
        Assert.True(seat.Value.Resumable);

        var pressed = await waker.Handle(Wake(First, text: string.Empty), Token);
        Assert.Equal(SindriErrors.WakeAgentUnreachable.Code, pressed.Error.Code);

        var chosen = await waker.Handle(Choose(Second, "antigravity", seat.Value.Generation), Token);
        Assert.Equal(SindriErrors.WakeAgentUnreachable.Code, chosen.Error.Code);
        Assert.Empty(await Requests(w));
    }

    // why: a failed views read must propagate from Holds and NeverBack rather than turning into OnlyByPress or false
    [Fact]
    public async Task A_view_read_error_is_propagated_by_holds_and_never_back()
    {
        var w = await World.Start(_home.Path);
        var resumed = Ended(SessionEndReason.Exit) with { Target = AgentId.From("codex"), Mode = LaunchMode.Resume, Resumes = _runLaunch };
        var views = new Launches(resumed) { ListError = SindriErrors.ViewsStalled.With("views rebuilding") };
        var gate = new CardResumeGate(views, w.Slice.Profiles, new InMemoryWorkflowRunStore(w.Slice.Clock), new InMemoryWorkflowStore(w.Slice.Clock), new FakeRepoCheckouts());
        using var opening = new OpenRequests(w.Slice.Clock);
        var notes = new CardSeatNotes(new CardAgentResume(views, w.Ledger, w.Slice.Events, w.Slice.Held, opening, (await Never.Start(w)).Cards, w.Old), new PassThroughScrubber(), gate);

        var held = await CardResumeGate.Holds(gate, resumed, pressed: false, Token);
        var never = await notes.NeverBack(resumed, Token);

        Assert.Equal(SindriErrors.ViewsStalled.Code, held.Error.Code);
        Assert.Equal(SindriErrors.ViewsStalled.Code, never.Error.Code);
    }

    // why: pressing Start on an ended run_skill step offers the agent picker and must honor a chosen agent, while a resumable run_agent step still refuses switching
    [Fact]
    public async Task A_person_can_pick_another_agent_when_starting_after_an_ended_skill_step()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, _) = await EndedStep(w, "codex", "run_skill");
        _ = await first.Waker().Handle(Wake(First, text: Typed), Token);
        var seat = (await first.Seat()).Value;

        var pressed = await first.Waker().Handle(Choose(Second, "antigravity", seat.Generation), Token);

        Assert.True(pressed.IsSuccess, pressed.IsError ? pressed.Error.Message : null);
        var asked = Assert.Single(await Requests(w));
        Assert.Equal((LaunchMode.Open, "antigravity", null), (asked.Mode, asked.Target.Value, asked.Resumes));
        Assert.Contains(Typed, asked.Say, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Picking_another_agent_on_a_resumable_step_is_still_refused()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (resumable, _) = await EndedStep(w, "codex", "run_agent");
        var waker = resumable.Waker();
        var seat = (await resumable.Seat()).Value;

        var refused = await waker.Handle(Choose(First, "antigravity", seat.Generation), Token);

        Assert.Equal(SindriErrors.WakeNotBuilt.Code, refused.Error.Code);
        Assert.Empty(await Requests(w));
    }

    // why: while a step's resume is still Requested (in-flight), the seat stays 'starting' and follow-up messages queue on it rather than failing with SND-WAKE-099
    [Fact]
    public async Task An_in_flight_resume_of_an_ended_step_keeps_the_seat_starting()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, step) = await EndedStep(w, "codex", "run_agent");
        var waker = first.Waker();

        var pressed = await waker.Handle(Wake(First, text: string.Empty), Token);
        Assert.True(pressed.IsSuccess, pressed.IsError ? pressed.Error.Message : null);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Running(asked) with { Mode = LaunchMode.Resume, Resumes = step, State = LaunchState.Requested, RequestedAt = w.Slice.Clock.GetUtcNow(), Sequence = 2 });

        var seat = (await first.Seat()).Value;
        Assert.Equal(("starting", "wake", asked.Launch.Value), (seat.State, seat.Route, seat.Launch));

        var followUp = await waker.Handle(Wake(Second, text: Typed), Token);
        Assert.True(followUp.IsSuccess, followUp.IsError ? followUp.Error.Message : null);
    }

    // why: sending text with a chosen agent on an ended run_skill step is not a bare Start press and must be refused rather than silently dropping the provider
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_text_wake_with_a_different_agent_on_an_ended_skill_step_is_refused(bool linked)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, _) = await EndedStep(w, "codex", "run_skill", linked);
        var waker = first.Waker();
        var seat = (await first.Seat()).Value;

        var refused = await waker.Handle(Choose(First, "antigravity", seat.Generation) with { Text = Typed }, Token);

        Assert.Equal(SindriErrors.WakeNotBuilt.Code, refused.Error.Code);
        Assert.Empty(await Requests(w));
        Assert.Empty((await w.Wakes.Open(_card, Token)).Value);
    }

    // why: SkillNodeLaunching does not add a session link on the card, so an unlinked run_skill step must still carry its waiting messages on Start and keep messages when unresumable
    [Fact]
    public async Task An_unlinked_ended_skill_step_still_hands_waiting_messages_to_the_new_agent()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, _) = await EndedStep(w, "codex", "run_skill", linked: false);

        var told = await first.Waker().Handle(Wake(First, text: Typed), Token);
        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Empty(await Requests(w));

        var pressed = await first.Waker().Handle(Wake(Second, text: string.Empty), Token);
        Assert.True(pressed.IsSuccess, pressed.IsError ? pressed.Error.Message : null);
        var asked = Assert.Single(await Requests(w));
        Assert.Equal((LaunchMode.Open, null), (asked.Mode, asked.Resumes));
        Assert.Contains(Typed, asked.Say, StringComparison.Ordinal);

        // while the replacement launch is still Requested (in-flight), follow-up messages aim at it rather than the ended skill step
        first.Views.Launches.Add(Running(asked) with { State = LaunchState.Requested, RequestedAt = w.Slice.Clock.GetUtcNow(), Sequence = 2 });
        var followUp = await first.Waker().Handle(Wake(Third, text: "also check Y"), Token);
        Assert.True(followUp.IsSuccess, followUp.IsError ? followUp.Error.Message : null);
        Assert.Equal(asked.Launch.Value, (await w.Wakes.Find(Third, Token)).Value!.Launch);
        Assert.DoesNotContain("Press Start", followUp.Value.Note ?? string.Empty, StringComparison.Ordinal);
    }

    // why: a custom or overridden catalog entry with resume: null has no way back through WakeCardAgentService and ICardSeats even when it reported a session id
    [Fact]
    public async Task An_agent_without_a_resume_command_has_no_way_back()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, _) = await EndedStep(w, AgentEntries.Aider.Id.Value, "run_agent");
        first.ExtraAgents.Add(AgentEntries.Aider);
        var waker = first.Waker();

        var seat = (await first.Seat()).Value;
        Assert.False(seat.Resumable);

        var told = await waker.Handle(Wake(First, text: Typed), Token);
        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Contains("no resume command", told.Value.Note, StringComparison.Ordinal);
        Assert.Empty(await Requests(w));

        var pressed = await waker.Handle(Wake(Second, text: string.Empty), Token);
        Assert.True(pressed.IsSuccess, pressed.IsError ? pressed.Error.Message : null);
        var asked = Assert.Single(await Requests(w));
        Assert.Equal((LaunchMode.Open, null), (asked.Mode, asked.Resumes));
        Assert.Contains(Typed, asked.Say, StringComparison.Ordinal);

        // before the replacement launch projects into views, a follow-up message aims at it instead of hitting NoWayBack on the old step
        var followUp = await waker.Handle(Wake(Third, text: "also check Y"), Token);
        Assert.True(followUp.IsSuccess, followUp.IsError ? followUp.Error.Message : null);
        Assert.Equal(asked.Launch.Value, (await w.Wakes.Find(Third, Token)).Value!.Launch);
        Assert.DoesNotContain("Press Start", followUp.Value.Note ?? string.Empty, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("claude-code", true)]
    [InlineData("codex", true)]
    [InlineData("antigravity", true)]
    [InlineData("codex", false)]
    public async Task Only_a_step_without_a_conversation_id_has_no_way_back(string agent, bool id)
    {
        var w = await World.Start(_home.Path);
        var (first, _) = await EndedStep(w, agent, "run_agent");
        if (!id)
        {
            first.Views.Launches[0] = first.Views.Launches[0] with { ReportedSessionId = null };
        }

        using var opening = new OpenRequests(w.Slice.Clock);
        var resume = new CardAgentResume(first.Views, w.Ledger, w.Slice.Events, w.Slice.Held, opening, first.Cards, w.Old);
        var stuck = await resume.NoWayBack((await first.Cards.Get(_card, Token)).Value!, Token);

        Assert.Equal(id, stuck.Value is null);
    }

    // why: while a run of the card is still open, an earlier unresumable step must not trigger NoWayBack handoff queuing
    [Fact]
    public async Task An_open_run_with_an_ended_skill_step_keeps_nothing_for_handoff()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, _) = await EndedStep(w, "codex", "run_skill");
        first.Views.Launches[0] = first.Views.Launches[0] with { ReportedSessionId = null };
        first.Views.Runs[0] = Run(StepRun, "running");

        var refused = await first.Waker().Handle(Wake(First, text: Typed), Token);

        Assert.Equal(SindriErrors.WakeNotBuilt.Code, refused.Error.Code);
        Assert.Null((await w.Wakes.Find(First, Token)).Value);
    }

    // why: a failed launch of another agent must not mask the card's ended step holder when checking a chosen agent
    [Fact]
    public async Task A_failed_launch_does_not_let_a_chosen_agent_bypass_a_steps_holder()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, _) = await EndedStep(w, "codex", "run_agent");
        var failed = Ended(SessionEndReason.Exit) with
        {
            Id = LaunchId.From("LCH-000000000000000000000000000000f1"),
            Target = AgentId.From("antigravity"),
            State = LaunchState.Failed,
            SessionId = null,
            ReportedSessionId = null,
            Sequence = 2,
        };
        first.Views.Launches.Add(failed);
        _ = await first.Cards.Link(new BoardCardLinking(_card, BoardCardLinkKind.Session, CardSessionLinks.RefOf(failed.Target, failed.Id)), Token);
        var waker = first.Waker();
        var seat = (await first.Seat()).Value;

        var refused = await waker.Handle(Choose(First, "antigravity", seat.Generation) with { Text = Typed }, Token);

        Assert.Equal(SindriErrors.WakeNotBuilt.Code, refused.Error.Code);
        Assert.Empty(await Requests(w));
    }

    // a card whose finished run had one step, which ended with a conversation its agent reported
    private static async Task<(Never First, LaunchId Step)> EndedStep(World w, string agent, string type, bool linked = true)
    {
        var first = await Never.Start(w);
        await Repos(w, "app", "web");
        var workflows = new InMemoryWorkflowStore(w.Slice.Clock);
        var runs = new InMemoryWorkflowRunStore(w.Slice.Clock);
        first.StepWorkflows = workflows;
        first.StepRuns = runs;
        await Recorded(workflows, runs, new JsonObject { ["repo"] = "app", ["prompt"] = "go" }, type);
        var step = Step(_runLaunch, sequence: 1) with { Target = AgentId.From(agent), SessionId = null, ReportedSessionId = SessionId.From(EndedConversation) };
        first.Views.Launches.Add(step);
        first.Views.Runs.Add(Run(StepRun, "succeeded"));
        if (linked)
        {
            _ = await first.Cards.Link(new BoardCardLinking(_card, BoardCardLinkKind.Session, CardSessionLinks.RefOf(step.Target, step.Id)), Token);
        }

        return (first, step.Id);
    }
}
