using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>#3200 (spec §5.3): Activate on a revision with no passing test asks "Not tested yet. Activate anyway?" first; a tested revision activates in one press. The workflow's `tested` is served by the test itself: it is the contract's field.</summary>
[Lane(TestLane.Unit)]
public sealed class ActivateConfirmTests
{
    private const string Off = "weekly-report";

    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The off workflow's detail: the found golden under another slug, off, with `tested` as given (null = the contract's untested).
    private void ServeOff(string? testedJson)
    {
        var detail = Golden("workflows-slug", "found");
        detail["slug"] = Off;
        detail["activeRevision"] = null;
        detail["revision"] = 2;
        detail["tested"] = testedJson is null ? null : System.Text.Json.Nodes.JsonNode.Parse(testedJson);
        _f.Server.WorkflowAnswers[Off] = new RouteAnswer(HttpStatusCode.OK, detail.ToJsonString());
        _f.Server.WorkflowRunsAnswers[Off] = RouteAnswer.Problem("workflows-slug-runs", "not-active");
    }

    private async Task<WorkflowsPageViewModel> Opened()
    {
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Off, Token);
        return page;
    }

    [Fact]
    public async Task Activate_on_an_untested_revision_asks_first_and_sends_nothing()
    {
        ServeOff(testedJson: null);
        var page = await Opened();

        await page.PressActivate(Token);

        Assert.Equal((true, 0), (page.IsConfirmingActivate, _f.Server.ActivatedWorkflows.Count));
    }

    [Fact]
    public async Task Activate_anyway_sends_untestedOk_and_closes_the_confirm()
    {
        ServeOff(testedJson: null);
        var page = await Opened();
        await page.PressActivate(Token);

        await page.ConfirmActivateAnyway(Token);

        Assert.Equal([Off], _f.Server.UntestedActivations);
        Assert.Equal([Off], _f.Server.ActivatedWorkflows);
        Assert.False(page.IsConfirmingActivate);
    }

    [Fact]
    public async Task Cancel_closes_the_confirm_and_sends_nothing()
    {
        ServeOff(testedJson: null);
        var page = await Opened();
        await page.PressActivate(Token);

        page.CancelActivateConfirm();

        Assert.Equal((false, 0), (page.IsConfirmingActivate, _f.Server.ActivatedWorkflows.Count));
    }

    [Fact]
    public async Task Test_run_first_closes_the_confirm_and_runs_the_fenced_test()
    {
        ServeOff(testedJson: null);
        var page = await Opened();
        await page.PressActivate(Token);

        await page.TestFirst(Token);

        Assert.Equal([(Off, false)], _f.Server.TestedWorkflows);
        Assert.Equal((false, 0), (page.IsConfirmingActivate, _f.Server.ActivatedWorkflows.Count));
    }

    [Fact]
    public async Task Activate_on_a_tested_revision_is_one_press_with_no_confirm()
    {
        ServeOff("""{"run":"weekly-report@2:1000000000","mode":"fenced"}""");
        var page = await Opened();

        await page.PressActivate(Token);

        Assert.Equal([Off], _f.Server.ActivatedWorkflows);
        Assert.Equal((0, false), (_f.Server.UntestedActivations.Count, page.IsConfirmingActivate));
    }

    [Theory]
    [InlineData(null, "Not tested")]
    [InlineData("""{"run":"weekly-report@2:1000000000","mode":"fenced"}""", "Passed (Fenced)")]
    [InlineData("""{"run":"weekly-report@2:1000000001","mode":"model"}""", "Passed (With model)")]
    public async Task The_header_says_the_tested_fact_in_the_modes_words(string? tested, string expected)
    {
        ServeOff(tested);

        var page = await Opened();

        Assert.Equal(expected, page.Runs.TestedText);
    }
}
