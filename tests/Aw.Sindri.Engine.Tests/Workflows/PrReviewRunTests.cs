using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Graph.Templates;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Testing.Forge;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>The 'pr-review' template through the engine (issue 6774, F7): a model call that fails, runs out of time or answers something unusable still ends in an answer, and it is never a 'pass'.</summary>
[Lane(TestLane.Integration)]
public sealed class PrReviewRunTests
{
    private static FakePullRequests Forge()
    {
        var pulls = new FakePullRequests(["github.com"]);
        _ = pulls.Add(new PullRepo("github.com", "acme", "app"), 1, "feat/x", "sha1");
        return pulls;
    }

    private static async Task<JsonNode> Answer(Result<string> said, params string[] unread)
    {
        await using var rig = await GraphRig.StartAsync([.. GraphBlockRegistry.PrReviewBlocks(new OneCheckout(unread), Forge(), new Plain()), new PromptBlock(new Model(said))]);
        var workflow = await rig.Define(GraphTemplates.Find("pr-review")!.Spec);
        var run = (await rig.Trigger(workflow, occurrence: 1, GraphConcurrency.Unlimited)).RunId;
        var final = await rig.Final(run);
        Assert.True(final.Status == WorkflowRunStatus.Succeeded, final.Error);
        return (await rig.NodeOutput(run, "report"))!["result"]!;
    }

    private static void CouldNotTell(JsonNode result, string why)
    {
        Assert.Equal("couldNotTell", result["verdict"]!.GetValue<string>());
        Assert.Contains(why, result["reason"]?.GetValue<string>() ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_model_call_that_fails_or_runs_out_of_time_answers_could_not_tell() =>
        CouldNotTell(await Answer(SindriErrors.GraphBlockFailed.With("the call timed out")), "gave no answer");

    [Theory]
    [InlineData("I approve this.", "gave no answer")]
    [InlineData("""{"verdict":"LGTM","findings":[]}""", "none of")]
    [InlineData("""{"verdict":"pass","findings":["looks broken"]}""", "findings could not be read")]
    public async Task An_answer_nobody_can_use_answers_could_not_tell(string said, string why) =>
        CouldNotTell(await Answer(said), why);

    [Fact]
    public async Task A_pass_over_a_file_that_was_left_out_answers_could_not_tell()
    {
        var result = await Answer("""{"verdict":"pass","findings":[]}""", "src/a.cs");

        CouldNotTell(result, "not read");
        Assert.Equal("""["src/a.cs"]""", result["unread"]!.ToJsonString());
    }

    [Fact]
    public async Task A_pass_with_a_blocking_finding_needs_changes()
    {
        var result = await Answer("""{"verdict":"pass","findings":[{"path":"src/a.cs","line":1,"severity":"blocking","text":"Loses data."}]}""");

        Assert.Equal("needsChanges", result["verdict"]!.GetValue<string>());
        Assert.Null(result["reason"]);
    }

    private sealed class Model(Result<string> said) : IGraphModelPort
    {
        public string Untrusted(string source, string text) => text;

        public ValueTask<Result<string>> Ask(string prompt, CancellationToken cancellationToken) => throw new InvalidOperationException("asked with tools");

        public ValueTask<Result<ModelAnswer>> AnswerWithoutTools(string prompt, CancellationToken cancellationToken) =>
            ValueTask.FromResult(said.IsError ? said.Error : Results.Success(new ModelAnswer(said.Value)));
    }

    private sealed class OneCheckout(string[] unread) : IPullCheckoutPort
    {
        public ValueTask<Result<PullCheckout>> Fetch(string? pull, WorkflowRunId run, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<PullCheckout>>(new PullCheckout("https://github.com/acme/app/pull/1", "web", "sha1", "main", "A title", "A description", ["src/a.cs"], 0, "the diff", unread, 8, 1000));

        public ValueTask<Result<PullCheckout>> Look(string? pull, WorkflowRunId run, CancellationToken cancellationToken) => Fetch(pull, run, cancellationToken);
    }

    private sealed class Plain : ITextScrubber
    {
        public string Scrub(string text) => text;
    }
}
