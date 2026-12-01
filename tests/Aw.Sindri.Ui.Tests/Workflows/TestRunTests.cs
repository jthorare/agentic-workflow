using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>#3200: Test run on a workflow's page sends the test call once, opens the started run's page, and says a refusal where Run now's refusals show.</summary>
[Lane(TestLane.Unit)]
public sealed class TestRunTests
{
    private const string TestRunId = "morning-check@1:1000000000";

    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<WorkflowsPageViewModel> OnRuns()
    {
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        return page;
    }

    [Fact]
    public async Task Test_run_sends_a_fenced_test_once_and_opens_the_started_run()
    {
        var page = await OnRuns();

        await page.TestRun(withModel: false, Token);

        Assert.Equal([(Slug, false)], _f.Server.TestedWorkflows);
        Assert.Equal((true, TestRunId, false), (page.IsRun, page.Run.Id, page.IsTesting));
    }

    [Fact]
    public async Task Test_with_model_asks_for_the_model()
    {
        var page = await OnRuns();

        await page.TestRun(withModel: true, Token);

        Assert.Equal([(Slug, true)], _f.Server.TestedWorkflows);
    }

    [Fact]
    public async Task A_refused_test_says_why_where_Run_now_errors_show_and_stays_on_the_runs()
    {
        var page = await OnRuns();
        _f.Server.TestWorkflowAnswer = RouteAnswer.Problem("workflows-slug-runs", "not-active");

        await page.TestRun(withModel: false, Token);

        Assert.Equal((true, string.Empty, true), (page.IsRuns, page.Run.Id, page.Runs.NoticeText.StartsWith("Couldn't start a test run. ", StringComparison.Ordinal)));
        Assert.False(page.IsTesting);
    }
}
