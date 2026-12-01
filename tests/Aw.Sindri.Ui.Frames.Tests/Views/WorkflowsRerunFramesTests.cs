using Avalonia.Automation;
using Avalonia.Controls;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Frames.Tests.Views;

/// <summary>#3204: a failed run's page offers "Re-run from here" on the failed step's failure card (a secondary action with a name a screen reader reads) and on the steps before it.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class WorkflowsRerunFramesTests : FrameHost
{
    [Fact]
    public Task The_failed_runs_card_and_its_earlier_steps_offer_Re_run_from_here() => OnUi(async () =>
    {
        Server.WorkflowAnswers[Slug] = RouteAnswer.Api("workflows-slug", "found");
        Server.WorkflowRunsAnswers[Slug] = RouteAnswer.Api("workflows-slug-runs", "list-three");
        Server.WorkflowRunAnswers[RunId] = RouteAnswer.Api("workflow-runs-run", "failed");
        var (window, shell) = await Connected(width: 1280, height: 1000);
        shell.GoTo(PageId.Workflows);
        await Until(window, () => shell.Workflows.Rows.Count > 0, "the Workflows page never read the list");
        await shell.Workflows.OpenWorkflow(Slug, CancellationToken.None);
        await shell.Workflows.OpenRun(RunId, CancellationToken.None);
        await Until(window, () => Visible(window, "RunFailureRerun"), "the failure card never showed Re-run from here");

        var card = Named<Button>(window, "RunFailureRerun");
        Assert.Equal("Re-run Check the repos from here", AutomationProperties.GetName(card));   // the name holds the visible "Re-run Check the repos"
        Assert.True(card.IsEffectivelyEnabled);
        Assert.True(Visible(window, "RerunFromHere"), "the step before the failed one has no Re-run from here");   // "start" succeeded; the failed step's own row leaves it to the card
        Assert.Equal("Re-run from here", AutomationProperties.GetName(Named<Button>(window, "RerunFromHere")));
    });
}
