using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>
/// #4656: a run that failed because the run its 'run_workflow' step called failed shows the failure card like any other failed step, and the card's
/// button opens the called run instead of the step.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class RunCalledRunFailureTests
{
    private const string Called = "nightly@1:7";
    private const string NodeError = "SND-GRAPH-102: the called run nightly@1:7 failed: node 'ask_more' failed: SND-GRAPH-135: the run has used 548 of its 100-token budget, so 'ask_more' did not start";
    private const string Sentence = "The run it called failed. A step didn't start: the run used its whole token budget.";

    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The failed golden, with its failed step turned into a 'run_workflow' step whose called run failed, as Sindri serves it.
    private async Task<WorkflowsPageViewModel> OnTheParentRun()
    {
        var served = Golden("workflow-runs-run", "failed");
        served["error"] = "node 'agent' failed: " + NodeError;
        var node = served["nodes"]!.AsArray().Single(n => string.Equals((string?)n!["node"], "agent", StringComparison.Ordinal))!.AsObject();
        node["error"] = NodeError;
        node["failure"] = new JsonObject
        {
            ["code"] = "SND-GRAPH-102",
            ["step"] = "Run workflow",
            ["sentence"] = Sentence,
            ["fixLabel"] = "Open that run",
            ["fixCommand"] = null,
            ["secondaryLabel"] = null,
            ["detail"] = NodeError,
        };
        _f.ServeRun(served);
        var called = Golden("workflow-runs-run", "finished");
        called["id"] = Called;
        called["slug"] = "nightly";
        _f.Server.WorkflowRunAnswers[Called] = new RouteAnswer(HttpStatusCode.OK, called.ToJsonString());
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        await page.OpenRun(RunId, Token);
        return page;
    }

    [Fact]
    public async Task The_card_names_the_step_says_the_sentence_and_keeps_the_engine_text_under_details()
    {
        var page = await OnTheParentRun();

        var failure = page.Run.Failure;
        Assert.NotNull(failure);
        Assert.Equal(("Failed at Run workflow", Sentence), (failure.HeadingText, failure.SentenceText));
        Assert.Equal("node 'agent' failed: " + NodeError, failure.DetailText);
        Assert.Equal((true, "Open that run", false), (failure.HasOpenFix, failure.OpenText, failure.HasCopyFix));
        Assert.False(page.Run.HasError, "the raw error line shows beside the card");
    }

    [Fact]
    public async Task Open_that_run_opens_the_called_run_on_its_own_workflow()
    {
        var page = await OnTheParentRun();

        await page.OpenFailedStep(Token);

        Assert.True(page.IsRun, "the page left the run level");
        Assert.Equal((Called, "nightly"), (page.Run.Id, page.Runs.Slug));
    }

    [Fact]
    public async Task Back_while_the_called_workflow_is_read_keeps_the_page_where_the_person_went()
    {
        var page = await OnTheParentRun();
        var gate = new TaskCompletionSource();
        _f.Server.WorkflowGates["nightly"] = gate;

        var opening = page.OpenFailedStep(Token);
        page.Back();
        gate.SetResult();
        await opening;

        Assert.False(page.IsRun, "the page went to the called run after the person left");
        Assert.NotEqual(Called, page.Run.Id);
    }

    [Fact]
    public async Task Another_workflow_opened_while_the_called_one_is_read_stays_open()
    {
        var page = await OnTheParentRun();
        var gate = new TaskCompletionSource();
        _f.Server.WorkflowGates["nightly"] = gate;

        var opening = page.OpenFailedStep(Token);
        var other = page.OpenWorkflow(Slug, Token);
        gate.SetResult();
        await opening;
        await other;

        Assert.Equal((true, Slug), (page.IsRuns, page.Runs.Slug));
    }

    [Fact]
    public async Task Another_failed_step_still_opens_the_step()
    {
        _f.ServeRun("failed");
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        await page.OpenRun(RunId, Token);

        await page.OpenFailedStep(Token);

        Assert.True(page.IsRuns, "the page did not go back up to the workflow");
    }
}
