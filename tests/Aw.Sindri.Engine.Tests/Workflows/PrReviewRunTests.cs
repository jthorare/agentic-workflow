using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Graph.Templates;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Infrastructure.Workflows;
using Aw.Sindri.Testing.Forge;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>The 'pr-review' template through the engine (issue 6774, F7): a review step that fails, runs out of time or reports something unusable still ends in an answer, and it is never a 'pass'.</summary>
[Lane(TestLane.Integration)]
public sealed class PrReviewRunTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static FakePullRequests Forge()
    {
        var pulls = new FakePullRequests(["github.com"]);
        _ = pulls.Add(new PullRepo("github.com", "acme", "app"), 1, "feat/x", "sha1");
        return pulls;
    }

    private static async Task<(GraphRig Rig, WorkflowRunId Run)> Start(FakeAgentNodeRuntime runtime)
    {
        var rig = await GraphRig.StartAsync(runtime, [.. GraphBlockRegistry.PrReviewBlocks(new OneCheckout(), Forge(), new Plain())]);
        var workflow = await rig.Define(GraphTemplates.Find("pr-review")!.Spec);
        var started = await rig.Trigger(workflow, occurrence: 1, GraphConcurrency.Unlimited);
        return (rig, started.RunId);
    }

    private static async Task<JsonNode> Answer(GraphRig rig, WorkflowRunId run)
    {
        var final = await rig.Final(run);
        Assert.True(final.Status == WorkflowRunStatus.Succeeded, final.Error);
        return (await rig.NodeOutput(run, "report"))!["result"]!;
    }

    private static void CouldNotTell(JsonNode result, string why)
    {
        Assert.Equal("couldNotTell", result["verdict"]!.GetValue<string>());
        Assert.Contains(why, result["reason"]?.GetValue<string>() ?? string.Empty, StringComparison.Ordinal);
    }

    private static async Task<JsonNode> Reported(string report)
    {
        var runtime = new FakeAgentNodeRuntime();
        var (rig, run) = await Start(runtime);
        await using var owned = rig;
        await runtime.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);
        var delivered = await rig.Control.Report(run, new AgentNodeReport(NodeId.From("review"), ItemIndex: 0, report, Human: false), Token);
        Assert.True(delivered.IsSuccess, delivered.IsError ? delivered.Error.Message : null);
        return await Answer(rig, run);
    }

    [Fact]
    public async Task A_review_step_that_fails_answers_could_not_tell()
    {
        var runtime = new FakeAgentNodeRuntime();
        var (rig, run) = await Start(runtime);
        await using var owned = rig;
        await runtime.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);
        runtime.End(new AgentSessionState(AgentSessionEnd.Exit, ExitCode: 1));

        CouldNotTell(await Answer(rig, run), "gave no report");
    }

    [Fact]
    public async Task A_review_step_that_runs_out_of_time_answers_could_not_tell()
    {
        var (rig, run) = await Start(new FakeAgentNodeRuntime { Timeout = TimeSpan.FromMinutes(1) });
        await using var owned = rig;

        CouldNotTell(await Answer(rig, run), "gave no report");
    }

    [Theory]
    [InlineData("""{"verdict":"LGTM","findings":[],"read":["src/a.cs"]}""", "none of")]
    [InlineData("""{"verdict":"pass","findings":["looks broken"],"read":["src/a.cs"]}""", "findings could not be read")]
    [InlineData("""{"verdict":"pass","findings":[],"read":[]}""", "not read")]
    public async Task A_report_that_says_nothing_usable_answers_could_not_tell(string report, string why) =>
        CouldNotTell(await Reported(report), why);

    [Fact]
    public async Task A_pass_with_a_blocking_finding_needs_changes()
    {
        var result = await Reported("""{"verdict":"pass","findings":[{"path":"src/a.cs","line":1,"severity":"blocking","text":"Loses data."}],"read":["src/a.cs"]}""");

        Assert.Equal("needsChanges", result["verdict"]!.GetValue<string>());
        Assert.Null(result["reason"]);
    }

    private sealed class OneCheckout : IPullCheckoutPort
    {
        public ValueTask<Result<PullCheckout>> Fetch(string? pull, WorkflowRunId run, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<PullCheckout>>(new PullCheckout("https://github.com/acme/app/pull/1", "web", "sha1", "main", "A title", "A description", ["src/a.cs"], 0));
    }

    private sealed class Plain : ITextScrubber
    {
        public string Scrub(string text) => text;
    }
}
