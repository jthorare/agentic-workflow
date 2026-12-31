using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Workflows;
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
        Serve(ask: 7, freeText);
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        await page.OpenRun(RunId, Token);
        return (page, Row(page));
    }

    private static NodeRunViewModel Row(WorkflowsPageViewModel page) => Assert.Single(page.Run.Questions);

    private void Serve(int ask, bool freeText = false, string question = "Ship?")
    {
        var run = JsonNode.Parse(RouteAnswer.Api("workflow-runs-run", "finished").Body)!;
        var row = run["nodes"]!.AsArray().First(n => string.Equals(n!["node"]!.GetValue<string>(), "agent", StringComparison.Ordinal))!;
        row["status"] = "running";
        row["question"] = new JsonObject { ["question"] = question, ["choices"] = new JsonArray("yes", "no"), ["observed"] = "Green.", ["recommended"] = "yes", ["ask"] = ask, ["freeText"] = freeText };
        _f.ServeRun(run);
    }

    [Fact]
    public async Task A_question_keeps_its_lines_and_indents()
    {
        var (page, _) = await Opened();
        Serve(8, question: "# Plan\r\n\r\n\r\n- one\u001b[31m  item\r   - two\n\n");
        await page.OpenRun(RunId, Token);

        Assert.Equal("# Plan\n\n- one item\n   - two", Row(page).QuestionText);
    }

    [Fact]
    public async Task A_long_indent_is_capped_so_it_cannot_push_the_question_off_the_screen()
    {
        var (page, _) = await Opened();
        Serve(8, question: "Plan\n" + new string(' ', 5000) + "- far");
        await page.OpenRun(RunId, Token);

        Assert.Equal("Plan\n" + new string(' ', 16) + "- far", Row(page).QuestionText);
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

    [Theory]
    [InlineData(7, "half typed")]
    [InlineData(8, "")]
    public async Task A_typed_answer_and_its_row_stay_across_a_read_until_the_step_asks_anew(int ask, string kept)
    {
        var (page, node) = await Opened();
        node.AnswerDraft = "half typed";
        Serve(ask);

        await page.OpenRun(RunId, Token);

        var row = Row(page);
        Assert.Equal(ask == 7, ReferenceEquals(node, row));
        Assert.Equal(kept, row.AnswerDraft);
    }
}
