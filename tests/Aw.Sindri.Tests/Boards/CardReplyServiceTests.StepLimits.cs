using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.Boards;

// why: a step's agent comes back with its step's settings, so only a step Sindri can't read is held (issue 6752)
public sealed partial class CardReplyServiceTests
{
    [Theory]
    [InlineData("", "dev@3:1", false)]
    [InlineData("noPush", "dev@3:1", false)]
    [InlineData("push", "dev@3:1", false)]
    [InlineData("readOnly", "dev@3:1", false)]
    [InlineData("", "other@1:1", true)]
    public async Task Only_a_step_sindri_can_read_comes_back_by_itself(string limit, string run, bool held)
    {
        var slice = (await World.Start(_home.Path)).Slice;
        var workflows = new InMemoryWorkflowStore(slice.Clock);
        var runs = new InMemoryWorkflowRunStore(slice.Clock);
        var config = new JsonObject { ["repo"] = "app", ["prompt"] = "go" };
        if (limit.Length > 0)
        {
            config[limit == "readOnly" ? "readOnlyRepos" : "allowPush"] = limit == "readOnly" ? new JsonArray("web") : JsonValue.Create(limit == "push");
        }

        var spec = new GraphSpec(1, "Dev", Description: null, Concurrency: null, Resources: null, [new GraphNode(NodeId.From("build"), "run_agent", Title: null, config)], []);
        var workflow = WorkflowId.From("WF-" + new string('0', 32));
        _ = (await workflows.Create(workflow, WorkflowSlug.From("dev"), spec, "human:thor", Token)).Value;
        _ = (await runs.Insert(new WorkflowRun(WorkflowRunId.From("dev@3:1"), workflow, 1, "{}", WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, KnownInstants.Epoch, EndedAt: null), Token)).Value;

        // why: the second row is a resume, which carries no step of its own
        var first = Ended(SessionEndReason.Exit) with { Id = LaunchId.From("LCH-" + new string('a', 32)), Step = new LaunchStep(Instance: null, State: null, Attempt: null, run, "build") };
        var again = Ended(SessionEndReason.Exit) with { Id = LaunchId.From("LCH-" + new string('b', 32)), Mode = LaunchMode.Resume, Resumes = first.Id };
        var views = new Launches();
        views.Rows.AddRange([first, again]);

        var told = await new CardResumeGate(views, slice.Profiles, runs, workflows).Blocks(again, Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.Equal(held, told.Value is not null);
        if (held)
        {
            Assert.Contains("can't tell what settings", told.Value!.Note, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_card_that_is_off_or_hands_off_never_says_the_ended_agent_comes_back(bool handsOff)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: "first words"), Token);
        first.Views.Launches.Add(Running(Assert.Single(await Requests(w))));
        w.Terminal.Now = TerminalInput.Ended;
        if (handsOff)
        {
            first.HandOff();
        }
        else
        {
            first.Cards.Card = first.Cards.Card with { Archived = true };
        }

        var card = (await first.Cards.Get(_card, Token)).Value!;
        var told = await first.Teller().Tell(card, new NewCardWake(_card, Second, "h2", "second words", "owner"), Token);

        Assert.DoesNotContain("comes back", told.IsError ? told.Error.Message : told.Value.Note ?? string.Empty, StringComparison.Ordinal);
    }

    // why: an agent that ended before its first turn may sit at Claude Code's trust question, and after two of those no pass starts another
    [Fact]
    public async Task An_ended_agent_that_never_had_a_turn_is_not_promised_to_come_back()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        var waker = first.Waker();
        _ = await waker.Handle(Wake(First, text: "first words"), Token);
        first.Views.Launches.Add(Running(Assert.Single(await Requests(w))));
        _ = first.Transcripts.Without(EndedConversation);
        w.Terminal.Now = TerminalInput.Ended;

        var told = await waker.Handle(Wake(Second, text: "second words"), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        Assert.DoesNotContain("comes back", told.Value.Note, StringComparison.Ordinal);
        Assert.Contains("kept", told.Value.Note, StringComparison.Ordinal);
    }
}
