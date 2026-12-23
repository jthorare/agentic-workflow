using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Workflows;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>A waiting step on the run page shows its question and answers it with one click (issue 5813).</summary>
[Lane(TestLane.Unit)]
public sealed class RunDetailAnswerTests
{
    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<(WorkflowsPageViewModel Page, NodeRunViewModel Node)> Opened(bool freeText = false)
    {
        var run = JsonNode.Parse(RouteAnswer.Api("workflow-runs-run", "finished").Body)!;
        var row = run["nodes"]!.AsArray().First(n => string.Equals(n!["node"]!.GetValue<string>(), "agent", StringComparison.Ordinal))!;
        row["status"] = "running";
        row["question"] = new JsonObject { ["question"] = "Ship?", ["choices"] = new JsonArray("yes", "no"), ["observed"] = "Green.", ["recommended"] = "yes", ["ask"] = 7, ["freeText"] = freeText };
        _f.ServeRun(run);
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        await page.OpenRun(RunId, Token);
        return (page, page.Run.Groups.Single(g => string.Equals(g.Node, "agent", StringComparison.Ordinal)).Runs[0]);
    }

    [Fact]
    public async Task A_choice_is_sent_once_and_the_run_is_read_again()
    {
        var (_, node) = await Opened();
        Assert.Equal((true, "Ship?", "Green.", false), (node.HasQuestion, node.QuestionText, node.ObservedText, node.TakesText));
        Assert.Equal(["yes (recommended)", "no"], node.Choices.Select(static c => c.Label), StringComparer.Ordinal);
        var reads = _f.Server.WorkflowRunCalls;

        await node.Answer("yes", Token);

        Assert.Equal([(RunId, "agent", new AnswerStepBody(Choice: "yes", Ask: 7))], _f.Server.AnsweredSteps);
        Assert.Equal(reads + 1, _f.Server.WorkflowRunCalls);
    }

    [Fact]
    public async Task With_free_text_the_step_has_buttons_and_a_box_and_each_sends_its_own_kind()
    {
        var (_, node) = await Opened(freeText: true);
        Assert.Equal((true, 2), (node.TakesText, node.Choices.Count));

        await node.Answer("rebase it first", Token);

        Assert.Equal([(RunId, "agent", new AnswerStepBody(Text: "rebase it first", Ask: 7))], _f.Server.AnsweredSteps);
    }

    [Fact]
    public async Task With_free_text_a_button_still_sends_a_choice()
    {
        var (_, node) = await Opened(freeText: true);

        await node.Answer("no", Token);

        Assert.Equal([(RunId, "agent", new AnswerStepBody(Choice: "no", Ask: 7))], _f.Server.AnsweredSteps);
    }
}
