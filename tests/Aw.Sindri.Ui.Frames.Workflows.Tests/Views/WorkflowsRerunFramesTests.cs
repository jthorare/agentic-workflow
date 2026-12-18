using System.Net;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Frames.Workflows.Tests.Views;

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

    // #4787: the caption under Re-run is wider than the button; it must not stretch the button columns and push Open away.
    [Fact]
    public Task The_caption_leaves_Run_revision_Re_run_and_Open_tight_and_sits_under_Re_run() => OnUi(async () =>
    {
        Server.WorkflowAnswers[Slug] = RouteAnswer.Api("workflows-slug", "found-latest");
        Server.WorkflowRunsAnswers[Slug] = RouteAnswer.Api("workflows-slug-runs", "list-three");
        var served = Golden("workflow-runs-run", "failed");   // why: the golden's fix copies a command; the card shows Open only for a label with no command
        var failure = served["nodes"]!.AsArray().Single(n => string.Equals((string?)n!["node"], "agent", StringComparison.Ordinal))!["failure"]!.AsObject();
        failure["fixLabel"] = "Open Check the repos";
        failure["fixCommand"] = null;
        Server.WorkflowRunAnswers[RunId] = new RouteAnswer(HttpStatusCode.OK, served.ToJsonString());
        var (window, shell) = await Connected(width: 1280, height: 1000);
        shell.GoTo(PageId.Workflows);
        await Until(window, () => shell.Workflows.Rows.Count > 0, "the Workflows page never read the list");
        await shell.Workflows.OpenWorkflow(Slug, CancellationToken.None);
        await shell.Workflows.OpenRun(RunId, CancellationToken.None);
        await Until(window, () => Visible(window, "RunFailureRerunNote") && Visible(window, "RunFailureOpen"), "the card never showed the caption and Open");

        var (newer, rerun, open, note) = (Box(window, "RunFailureRunNewer"), Box(window, "RunFailureRerun"), Box(window, "RunFailureOpen"), Box(window, "RunFailureRerunNote"));
        Assert.True(open.Left - rerun.Right <= 12, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Open floats {open.Left - rerun.Right}px right of Re-run"));
        Assert.True(rerun.Left - newer.Right <= 12, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Re-run floats {rerun.Left - newer.Right}px right of Run revision"));
        Assert.True(Math.Abs(note.Left - rerun.Left) <= 1, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"the caption starts at {note.Left}, Re-run at {rerun.Left}"));
        Assert.True(note.Top >= rerun.Bottom, "the caption is not under Re-run");
    });

    private static Rect Box(Window window, string name)
    {
        var control = Named<Control>(window, name);
        return new Rect(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);   // why: the control is in the window
    }
}
