using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>#3204: "Re-run from here" on a run's page. Which steps offer it, the one call it sends, what each answer does, and the line on a run that is itself a re-run.</summary>
[Lane(TestLane.Unit)]
public sealed class RunRerunTests
{
    private const string NewRun = "morning-check@1:4";   // what the fake's default re-run answer starts

    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The "finished" golden with its status and node runs replaced: [node, itemIndex, status] per node run.
    private void ServeNodes(string status, params (string Node, int Item, string Status)[] nodes)
    {
        var run = Golden("workflow-runs-run", "finished");
        run["status"] = status;
        run["nodes"] = new JsonArray([.. nodes.Select(static n => (JsonNode?)new JsonObject { ["node"] = n.Node, ["itemIndex"] = n.Item, ["status"] = n.Status, ["input"] = null, ["output"] = null, ["truncated"] = false, ["error"] = null, ["agent"] = null, ["raw"] = null, ["seconds"] = null })]);
        _f.ServeRun(run);
    }

    private const string LoopSpec = """
        {"version":1,"name":"Loop","nodes":[{"id":"start","type":"manual","config":{}},{"id":"each","type":"for_each","config":{}},{"id":"body","type":"transform","config":{}},{"id":"gather","type":"collect","config":{}}],"edges":[{"from":"start","to":"each"},{"from":"each","to":"body"},{"from":"body","to":"gather"}]}
        """;

    // The workflow the page reads, with its spec replaced and one position per node.
    private void ServeSpec(string spec)
    {
        var workflow = Golden("workflows-slug", "found");
        var parsed = JsonNode.Parse(spec)!;
        workflow["spec"] = parsed;
        workflow["positions"] = new JsonArray([.. parsed["nodes"]!.AsArray().Select(static (n, i) => (JsonNode?)new JsonObject { ["node"] = n!["id"]!.GetValue<string>(), ["x"] = i * 280, ["y"] = 0 })]);
        _f.Server.WorkflowAnswers[Slug] = new RouteAnswer(HttpStatusCode.OK, workflow.ToJsonString());
    }

    // A failed run of LoopSpec: the first item's body step failed and the run stopped there.
    private void ServeFailedLoopBody()
    {
        ServeSpec(LoopSpec);
        var run = Golden("workflow-runs-run", "failed");
        var failed = run["nodes"]![1]!.DeepClone();
        failed["node"] = "body";
        failed["itemIndex"] = 1;
        run["error"] = "node 'body' failed: SND-LAUNCH-003: the agent target 'claude-code' is not installed";
        run["nodes"] = new JsonArray(Node("start", 0, "succeeded"), Node("each", 0, "succeeded"), failed);
        _f.ServeRun(run);
    }

    private const string SiblingSpec = """
        {"version":1,"name":"Siblings","nodes":[{"id":"start","type":"manual","config":{}},{"id":"one","type":"transform","config":{}},{"id":"two","type":"transform","config":{}},{"id":"after","type":"transform","config":{}}],"edges":[{"from":"start","to":"one"},{"from":"start","to":"two"},{"from":"one","to":"after"}]}
        """;

    // A failed run of SiblingSpec: "one" failed, its parallel sibling "two" succeeded after it in the list, and "after" never ran.
    private void ServeFailedSibling()
    {
        ServeSpec(SiblingSpec);
        var run = Golden("workflow-runs-run", "failed");
        var failed = run["nodes"]![1]!.DeepClone();
        failed["node"] = "one";
        run["error"] = "node 'one' failed: SND-LAUNCH-003: the agent target 'claude-code' is not installed";
        run["nodes"] = new JsonArray(Node("start", 0, "succeeded"), failed, Node("two", 0, "succeeded"), Node("after", 0, "skipped"));
        _f.ServeRun(run);
    }

    private static JsonObject Node(string node, int item, string status) =>
        new() { ["node"] = node, ["itemIndex"] = item, ["status"] = status, ["input"] = null, ["output"] = null, ["truncated"] = false, ["error"] = null, ["agent"] = null, ["raw"] = null, ["seconds"] = null };

    private void ServeNewRun()
    {
        var run = Golden("workflow-runs-run", "finished");
        run["id"] = NewRun;
        _f.Server.WorkflowRunAnswers[NewRun] = new RouteAnswer(HttpStatusCode.OK, run.ToJsonString());
    }

    private async Task<WorkflowsPageViewModel> Opened()
    {
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        await page.OpenRun(RunId, Token);
        return page;
    }

    private static NodeRunViewModel Row(WorkflowsPageViewModel page, string node) => page.Run.Groups.Single(g => string.Equals(g.Node, node, StringComparison.Ordinal)).Runs[0];

    [Fact]
    public async Task An_ended_run_offers_the_action_on_each_of_its_steps()
    {
        var page = await Opened();

        Assert.True(Row(page, "start").CanRerun);
        Assert.True(Row(page, "agent").CanRerun);
        Assert.Equal("Re-run from here", Row(page, "agent").RerunText);
    }

    [Theory]
    [InlineData("running")]
    [InlineData("waiting")]
    public async Task A_run_still_going_offers_none(string status)
    {
        ServeNodes(status, ("start", 0, "succeeded"), ("agent", 0, status));

        var page = await Opened();

        Assert.All(page.Run.Groups.SelectMany(static g => g.Runs), static r => Assert.False(r.CanRerun));
    }

    [Fact]
    public async Task Steps_after_the_first_failed_one_offer_none()
    {
        ServeNodes("failed", ("one", 0, "succeeded"), ("two", 0, "failed"), ("three", 0, "succeeded"));

        var page = await Opened();

        Assert.Equal([true, true, false], page.Run.Groups.Select(static g => g.Runs[0].CanRerun));   // the engine refuses a step after a failed one (SND-GRAPH-126)
    }

    [Fact]
    public async Task A_step_in_a_for_each_body_offers_none_but_the_for_each_step_does()
    {
        ServeNodes("succeeded", ("start", 0, "succeeded"), ("each", 0, "succeeded"), ("body", 1, "succeeded"), ("body", 2, "succeeded"));

        var page = await Opened();

        Assert.True(Row(page, "each").CanRerun);
        Assert.All(page.Run.Groups.Single(static g => string.Equals(g.Node, "body", StringComparison.Ordinal)).Runs, static r => Assert.False(r.CanRerun));
    }

    [Fact]
    public async Task A_failed_step_of_a_loop_body_offers_its_action_from_the_for_each_step()
    {
        ServeFailedLoopBody();
        ServeNewRun();
        var page = await Opened();

        Assert.True(page.Run.Failure?.CanRerun);   // the engine refuses a body step and says to re-run from its for_each
        Assert.True(Row(page, "each").CanRerun);
        await page.Run.Failure!.Rerun(Token);

        Assert.Equal([(RunId, "each")], _f.Server.RerunWorkflowRuns);
    }

    [Fact]
    public async Task A_step_parallel_to_the_failed_one_offers_its_action_though_it_is_listed_after_it()
    {
        ServeFailedSibling();
        var page = await Opened();

        Assert.True(Row(page, "two").CanRerun);   // the engine only refuses a step after a failed one in the graph (SND-GRAPH-126)
        Assert.True(Row(page, "start").CanRerun);
        Assert.True(page.Run.Failure?.CanRerun);
        Assert.False(Row(page, "after").CanRerun);   // "one" feeds it and failed
    }

    [Fact]
    public async Task A_step_the_run_skipped_does_not_offer_the_action()
    {
        ServeSpec(SiblingSpec);
        ServeNodes("succeeded", ("start", 0, "succeeded"), ("one", 0, "succeeded"), ("two", 0, "skipped"));
        var page = await Opened();

        Assert.True(Row(page, "one").CanRerun);
        Assert.False(Row(page, "two").CanRerun);   // the branch to it was not taken: the engine refuses it (SND-GRAPH-127)
    }

    [Fact]
    public async Task A_run_of_a_deleted_workflow_offers_no_action()
    {
        var workflow = Golden("workflows-slug", "found");
        workflow["archivedAt"] = "2026-01-02T00:00:00Z";
        _f.Server.WorkflowAnswers[Slug] = new RouteAnswer(HttpStatusCode.OK, workflow.ToJsonString());
        _f.ServeRun("failed");

        var page = await Opened();

        Assert.NotNull(page.Run.Failure);
        Assert.False(page.Run.Failure.CanRerun);   // the engine refuses with SND-GRAPH-008: the workflow is gone
        Assert.All(page.Run.Groups.SelectMany(static g => g.Runs), static r => Assert.False(r.CanRerun));
    }

    [Fact]
    public async Task The_failed_step_has_its_action_on_the_failure_card_and_not_twice()
    {
        _f.ServeRun("failed");

        var page = await Opened();

        Assert.True(page.Run.Failure?.CanRerun);
        Assert.False(Row(page, "agent").CanRerun);   // the card carries it
        Assert.True(Row(page, "start").CanRerun);
    }

    [Fact]
    public async Task Pressing_it_sends_one_rerun_with_the_step_and_opens_the_new_run()
    {
        ServeNewRun();
        var page = await Opened();

        await Row(page, "agent").Rerun(Token);

        Assert.Equal([(RunId, "agent")], _f.Server.RerunWorkflowRuns);
        Assert.Equal(NewRun, page.Run.Id);
        Assert.True(page.IsRun);
    }

    [Fact]
    public async Task The_failure_cards_action_sends_the_failed_step()
    {
        _f.ServeRun("failed");
        ServeNewRun();
        var page = await Opened();

        await page.Run.Failure!.Rerun(Token);

        Assert.Equal([(RunId, "agent")], _f.Server.RerunWorkflowRuns);
        Assert.Equal(NewRun, page.Run.Id);
    }

    [Fact]
    public async Task A_second_press_while_the_call_is_on_the_way_sends_nothing()
    {
        ServeNewRun();
        var page = await Opened();
        var held = new TaskCompletionSource();
        _f.Server.RerunWorkflowRunGate = held;
        var row = Row(page, "agent");

        var first = row.Rerun(Token);
        Assert.False(row.CanPressRerun);
        Assert.Equal("Re-running…", row.RerunText);
        await row.Rerun(Token);
        held.SetResult();
        await first;

        _ = Assert.Single(_f.Server.RerunWorkflowRuns);
    }

    [Fact]
    public async Task A_run_read_while_the_call_is_on_the_way_keeps_the_action_off_on_the_card_and_the_rows()
    {
        _f.ServeRun("failed");
        ServeNewRun();
        var page = await Opened();
        var held = new TaskCompletionSource();
        _f.Server.RerunWorkflowRunGate = held;
        var first = page.Run.Failure!.Rerun(Token);

        await page.Run.Read(Url, RunId, Token);   // a workflow event re-reads the open run and builds the card and rows again

        Assert.False(page.Run.Failure!.CanPressRerun);
        Assert.False(Row(page, "start").CanPressRerun);
        held.SetResult();
        await first;
    }

    [Fact]
    public async Task A_refusal_shows_its_message_stays_on_the_run_and_the_action_comes_back()
    {
        _f.Server.RerunWorkflowRunAnswer = RouteAnswer.Problem(HttpStatusCode.Conflict, "SND-GRAPH-126", "an earlier step failed");
        var page = await Opened();
        var row = Row(page, "agent");

        await row.Rerun(Token);

        Assert.StartsWith("Couldn't re-run from this step.", page.Run.NoticeText, StringComparison.Ordinal);
        Assert.Equal(RunId, page.Run.Id);
        Assert.True(Row(page, "agent").CanPressRerun);
        Assert.True(row.CanPressRerun);
    }

    [Theory]
    [InlineData("queued", "The re-run is queued: another run of this workflow is still going.")]
    [InlineData("skipped", "The re-run was skipped: another run of this workflow is in flight.")]
    public async Task A_queued_or_skipped_re_run_says_so_and_stays_on_the_run(string status, string note)
    {
        _f.Server.RerunWorkflowRunAnswer = new RouteAnswer(HttpStatusCode.OK, $$"""{"run":"{{NewRun}}","status":"{{status}}","source":"{{RunId}}","restored":[],"rerun":[]}""");
        var page = await Opened();

        await Row(page, "agent").Rerun(Token);

        Assert.Equal(note, page.Run.NoticeText);
        Assert.Equal(RunId, page.Run.Id);
    }

    [Fact]
    public async Task A_run_that_is_a_re_run_says_which_run_and_step_it_re_ran_and_the_line_opens_that_run()
    {
        var run = Golden("workflow-runs-run", "finished");
        run["id"] = NewRun;
        run["trigger"] = JsonNode.Parse($$"""{"kind":"rerun","of":"{{RunId}}","fromNode":"agent"}""");
        run["triggerKind"] = "rerun";
        _f.Server.WorkflowRunAnswers[NewRun] = new RouteAnswer(HttpStatusCode.OK, run.ToJsonString());
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);

        await page.OpenRun(NewRun, Token);

        Assert.True(page.Run.HasRerunOf);
        Assert.Equal("Re-run of run #1 from Check the repos", page.Run.RerunOfText);   // the step's title in the revision, not its id
        Assert.Equal("Started by a re-run", page.Run.TriggerText);
        await page.OpenRun(page.Run.RerunOfId, Token);
        Assert.Equal(RunId, page.Run.Id);
        Assert.False(page.Run.HasRerunOf);
    }

    [Fact]
    public async Task A_re_run_of_another_revision_names_its_step_by_the_title_that_revision_gave_it()
    {
        var workflow = Golden("workflows-slug", "found");
        workflow["revision"] = 2;
        workflow["spec"]!["nodes"]![1]!["title"] = "Second look";
        _f.Server.WorkflowAtAnswers[(Slug, 2)] = new RouteAnswer(HttpStatusCode.OK, workflow.ToJsonString());
        var run = Golden("workflow-runs-run", "finished");
        run["id"] = NewRun;
        run["revision"] = 2;
        run["trigger"] = JsonNode.Parse($$"""{"kind":"rerun","of":"{{RunId}}","fromNode":"agent"}""");
        run["triggerKind"] = "rerun";
        _f.Server.WorkflowRunAnswers[NewRun] = new RouteAnswer(HttpStatusCode.OK, run.ToJsonString());
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);

        await page.OpenRun(NewRun, Token);
        await page.Run.RevisionRead;

        Assert.Equal("Re-run of run #1 from Second look", page.Run.RerunOfText);   // the page read revision 1; the run walked revision 2
    }
}
