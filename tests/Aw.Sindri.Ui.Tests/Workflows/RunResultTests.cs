using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Workflows;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>What a finished run produced, in words a person can act on (#6549): the pull request and the last agent's verdict line.</summary>
[Lane(TestLane.Unit)]
public sealed class RunResultTests
{
    private const string Pr = "https://github.com/octo/repo/pull/48";

    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_pull_request_an_agent_named_is_a_link_and_the_verdict_is_one_line()
    {
        var run = await Opened($"Draft pull request: {Pr} (Fixes #6), head abc.\n\nMore.", status: null);

        Assert.Equal((true, "Pull request #48", Pr, "Draft pull request: " + Pr + " (Fixes #6), head abc."), (run.HasOutputs, run.PullRequestText, run.PullRequestUrl?.ToString(), run.VerdictText));
    }

    [Theory]
    [InlineData("Draft pull request: " + Pr + "\nIt touches the same file as https://github.com/octo/repo/pull/7", "Pull request #48")]
    [InlineData("See https://github.com/octo/repo/pull/7 first. Draft pull request: " + Pr, "Pull request #48")]
    [InlineData("Compared with " + Pr + ", again " + Pr, "Pull request #48")]
    [InlineData("Compared with " + Pr + " and https://github.com/octo/repo/pull/7", "")]
    public async Task A_pull_request_the_answer_only_cites_is_not_linked_as_the_runs_own(string summary, string expected)
    {
        var run = await Opened(summary, status: null);

        Assert.Equal(expected, run.PullRequestText);
    }

    [Theory]
    [InlineData("\n**Review result: no blocking findings.**\nChecked by me", "Review result: no blocking findings.")]
    [InlineData("## Verdict: two faults", "Verdict: two faults")]
    public async Task The_verdict_is_the_first_line_without_its_markdown(string summary, string expected)
    {
        var run = await Opened(summary, status: null);

        Assert.Equal(expected, run.VerdictText);
    }

    [Fact]
    public async Task A_long_first_line_is_cut()
    {
        var run = await Opened(new string('a', 400), status: null);

        Assert.Equal(new string('a', 160) + "…", run.VerdictText);
    }

    [Fact]
    public async Task A_run_with_no_agent_text_has_no_link_and_no_verdict()
    {
        var run = await _f.OpenedRun(Token);

        Assert.Equal((false, string.Empty, false, string.Empty), (run.HasPullRequest, run.PullRequestText, run.HasVerdict, run.VerdictText));
    }

    [Fact]
    public async Task A_run_that_is_still_going_shows_no_result()
    {
        var run = await Opened($"Draft pull request: {Pr}", "running");

        Assert.Equal((false, false), (run.HasPullRequest, run.HasVerdict));
    }

    [Theory]
    [InlineData("""{"tell":{}}""", "")]
    [InlineData("""{"tell":{},"build":{"pr":1}}""", """{"build":{"pr":1}}""")]
    [InlineData("no drift", "no drift")]
    [InlineData("""{"cut":"of""", """{"cut":"of""")]
    public async Task The_runs_list_leaves_out_steps_that_produced_nothing(string served, string expected)
    {
        var list = WorkflowsFixture.Golden("workflows-slug-runs", "list-three");
        list["runs"]![0]!["result"] = served;
        _f.Server.WorkflowRunsAnswers[WorkflowsFixture.Slug] = new RouteAnswer(HttpStatusCode.OK, list.ToJsonString());

        var page = await _f.Shown(Token);
        await page.OpenWorkflow(WorkflowsFixture.Slug, Token);

        Assert.Equal(expected, page.Runs.Rows[0].ResultText);
    }

    // The golden run with its "agent" step (run_agent in the golden workflow) answering a summary.
    private async Task<RunDetailViewModel> Opened(string summary, string? status)
    {
        var served = WorkflowsFixture.Golden("workflow-runs-run", "finished");
        var agent = served["nodes"]!.AsArray().Single(n => string.Equals((string?)n!["node"], "agent", StringComparison.Ordinal))!;
        agent["output"] = new JsonObject { ["summary"] = summary };
        served["status"] = status ?? "succeeded";
        _f.ServeRun(served);
        return await _f.OpenedRun(Token);
    }
}
