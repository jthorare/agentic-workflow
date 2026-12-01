using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>#3200: a test run's page says "test N" and lists each step's "would have" rows as Sindri recorded them; a live run's page is unchanged. The test run's JSON is the contract (mode "test", outputs["would"]), served here by the test itself.</summary>
[Lane(TestLane.Unit)]
public sealed class TestRunPageTests
{
    private const string TestRunId = "morning-check@1:1000000002";

    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private void ServeTestRun()
    {
        var run = Golden("workflow-runs-run", "finished");
        run["id"] = TestRunId;
        run["mode"] = "test";
        run["nodes"]![1]!["output"] = JsonNode.Parse("""{"text":"no drift","would":["would have: notify 'Main gate red'","would have: POST example.test/hook"]}""");
        _f.Server.WorkflowRunAnswers[TestRunId] = new RouteAnswer(System.Net.HttpStatusCode.OK, run.ToJsonString());
    }

    [Fact]
    public async Task A_test_run_is_titled_test_N_counted_from_1()
    {
        ServeTestRun();
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);

        await page.OpenRun(TestRunId, Token);

        Assert.Equal(("test 3", true), (page.PageTitle, page.Run.IsTest));
    }

    [Fact]
    public async Task A_step_of_a_test_run_lists_the_would_have_rows_in_the_order_served()
    {
        ServeTestRun();
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);

        await page.OpenRun(TestRunId, Token);

        var steps = page.Run.Groups.SelectMany(g => g.Runs).ToList();
        var agent = steps.Single(r => r.Node == "agent");
        Assert.Equal(["would have: notify 'Main gate red'", "would have: POST example.test/hook"], agent.Would);
        Assert.True(agent.HasWould);
        Assert.DoesNotContain(steps, r => r.Node == "start" && r.HasWould);
    }

    [Fact]
    public async Task A_live_run_keeps_its_id_as_the_title_and_has_no_would_rows()
    {
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);

        await page.OpenRun(RunId, Token);

        Assert.Equal((RunId, false), (page.PageTitle, page.Run.IsTest));
        Assert.DoesNotContain(page.Run.Groups.SelectMany(g => g.Runs), r => r.HasWould);
    }
}
