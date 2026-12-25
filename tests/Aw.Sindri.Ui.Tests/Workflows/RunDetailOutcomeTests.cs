using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>A run that says it stopped or had nothing to do is not drawn as a success, on the run page and in the list (issue 6358).</summary>
[Lane(TestLane.Unit)]
public sealed class RunDetailOutcomeTests
{
    private const string Said = "Stopped at Review the plan. Nothing was built.";

    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static JsonObject Outcome(string kind) => new() { ["kind"] = kind, ["text"] = Said, ["by"] = "person" };

    [Theory]
    [InlineData("stopped", "Stopped", "neutral")]
    [InlineData("nothing", "Nothing to do", "neutral")]
    [InlineData("later", "Ended", "neutral")]
    [InlineData("done", "Succeeded", "ok")]
    public async Task The_run_page_says_how_the_run_ended(string kind, string word, string tone)
    {
        var served = Golden("workflow-runs-run", "finished");
        served["outcome"] = Outcome(kind);
        _f.ServeRun(served);

        var run = await _f.OpenedRun(Token);

        Assert.Equal((word, tone, Said), (run.ChipWord, run.ChipToneWord, run.OutcomeText));
    }

    [Theory]
    [InlineData("stopped", "Stopped ", "neutral")]
    [InlineData("nothing", "Nothing to do ", "neutral")]
    [InlineData("other", "Ended ", "neutral")]
    [InlineData(null, "Succeeded ", "ok")]
    public async Task The_list_says_how_the_last_run_ended(string? kind, string starts, string tone)
    {
        var row = new JsonObject
        {
            ["slug"] = "plan",
            ["name"] = "Plan",
            ["activeRevision"] = 1,
            ["latestRevision"] = 1,
            ["changedBy"] = "owner",
            ["changedAt"] = "2025-12-29T00:00:00Z",
            ["lastRun"] = new JsonObject { ["run"] = "plan@1:1", ["status"] = "succeeded", ["at"] = "2025-12-31T23:00:00Z", ["outcome"] = kind },
        };
        _f.Server.WorkflowsAnswer = new(System.Net.HttpStatusCode.OK, new JsonObject { ["workflows"] = new JsonArray(row) }.ToJsonString());

        var shown = await _f.Shown(Token);

        var listed = Assert.Single(shown.Rows);
        Assert.StartsWith(starts, listed.LastRunText, StringComparison.Ordinal);
        Assert.Equal(tone, listed.LastRunToneWord);
    }
}
