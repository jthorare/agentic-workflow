using System.Text.Json.Nodes;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Workflow;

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
