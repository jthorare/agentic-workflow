using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>#3033 on the page: a "/" in a step's text field opens the picker with the rows of the steps upstream of that step and the newest run's values; a fix for GRAPH-PROMPT-001 opens it on the question field.</summary>
[Lane(TestLane.Unit)]
public sealed class FieldPickerFieldTests
{
    private const string NewestRun = "morning-check@1:3";   // the first row of the "list-three" golden

    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<WorkflowsPageViewModel> OnAgentSheet()
    {
        _f.Server.WorkflowBlocksAnswer = RouteAnswer.Api("workflows-blocks", "listed");
        _f.Server.ValidateWorkflowAnswer = RouteAnswer.UiScenarios("workflows-validate", "prompt-reads-no-data");
        var run = Golden("workflow-runs-run", "finished");
        run["id"] = NewestRun;
        run["nodes"]!.AsArray()[0]!["output"] = JsonNode.Parse("""{"payload":{"pr":7}}""");
        _f.Server.WorkflowRunAnswers[NewestRun] = new RouteAnswer(HttpStatusCode.OK, run.ToJsonString());
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        await page.FindingsRead;
        Assert.True(page.Runs.Graph!.SelectNode("agent"));
        await page.OpenSettings(Token);
        return page;
    }

    private static ConfigFieldViewModel Prompt(WorkflowsPageViewModel page) =>
        page.Editor.Fields.Single(static f => string.Equals(f.Name, "prompt", StringComparison.Ordinal));

    [Fact]
    public async Task A_slash_in_the_prompt_opens_the_picker_with_the_trigger_and_the_newest_runs_value()
    {
        var page = await OnAgentSheet();
        var prompt = Prompt(page);

        Assert.True(prompt.TryOpenPicker("/", 1));
        await prompt.Picker.Filled;

        Assert.Equal(["trigger.payload"], prompt.Picker.Rows.Select(static r => r.Reference), StringComparer.Ordinal);   // the step itself is not offered
        Assert.Equal("""{"pr":7}""", prompt.Picker.Rows[0].Sample);
    }

    [Fact]
    public async Task A_slash_inside_a_url_opens_nothing()
    {
        var page = await OnAgentSheet();
        var prompt = Prompt(page);

        Assert.False(prompt.TryOpenPicker("see https:/", 11));

        Assert.False(prompt.Picker.IsOpen);
    }

    [Fact]
    public async Task The_fix_opens_the_picker_on_the_question_field_once_and_clears_the_ask()
    {
        var page = await OnAgentSheet();
        await page.FixFinding(Assert.Single(page.Findings.All), Token);
        Assert.True(page.IsFieldPickerAsked);

        Assert.True(page.OpenAskedFieldPicker());

        Assert.True(Prompt(page).Picker.IsOpen);
        Assert.False(page.IsFieldPickerAsked);
        Assert.False(page.OpenAskedFieldPicker());   // asked once: the next focus opens nothing
    }
}
