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
using System.Text.Json.Nodes;

namespace Aw.Sindri.Tests.Boards;

// why: a resume starts without the limits its workflow step set, so only a step known to have none comes back by itself (issue 6752)
public sealed partial class CardReplyServiceTests
{
    [Theory]
    [InlineData(false, "dev@3:1", false)]
    [InlineData(true, "dev@3:1", true)]
    [InlineData(false, "other@1:1", true)]
    public async Task Only_a_step_known_to_have_no_limits_comes_back_by_itself(bool readOnly, string run, bool held)
    {
        var slice = (await World.Start(_home.Path)).Slice;
        var workflows = new InMemoryWorkflowStore(slice.Clock);
        var runs = new InMemoryWorkflowRunStore(slice.Clock);
        var config = new JsonObject { ["repo"] = "app", ["prompt"] = "go" };
        if (readOnly)
        {
            config["readOnlyRepos"] = new JsonArray("web");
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
}
