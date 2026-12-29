using System.Text.Json.Nodes;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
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
        var row = Step(_runLaunch, sequence: 1) with { Target = AgentId.From(agent), Repo = RepoName.From("app") };
        var folders = new FakeRepoCheckouts().Reaching("/src/app", FolderReach.Gone);

        var held = await CardResumeGate.Holds(new CardResumeGate(new Launches(row), w.Slice.Profiles, new InMemoryWorkflowRunStore(w.Slice.Clock), new InMemoryWorkflowStore(w.Slice.Clock), folders), row, pressed: true, Token);

        Assert.Contains(says, held.Value?.Note, StringComparison.Ordinal);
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

        var resume = new CardAgentResume(first.Views, w.Ledger, w.Slice.Events, w.Slice.Held, new OpenRequests(w.Slice.Clock), first.Cards, w.Old);
        var stuck = await resume.NoWayBack((await first.Cards.Get(_card, Token)).Value!, Token);

        Assert.Equal(id, stuck.Value is null);
    }

    // a card whose finished run had one step, which ended with a conversation its agent reported
    private static async Task<(Never First, LaunchId Step)> EndedStep(World w, string agent, string type)
    {
        var first = await Never.Start(w);
        await Repos(w, "app", "web");
        await Recorded(first.StepWorkflows = new InMemoryWorkflowStore(w.Slice.Clock), first.StepRuns = new InMemoryWorkflowRunStore(w.Slice.Clock), new JsonObject { ["repo"] = "app", ["prompt"] = "go" }, type);
        var step = Step(_runLaunch, sequence: 1) with { Target = AgentId.From(agent), SessionId = null, ReportedSessionId = SessionId.From(EndedConversation) };
        first.Views.Launches.Add(step);
        first.Views.Runs.Add(Run(StepRun, "succeeded"));
        _ = await first.Cards.Link(new BoardCardLinking(_card, BoardCardLinkKind.Session, CardSessionLinks.RefOf(step.Id)), Token);
        return (first, step.Id);
    }
}
