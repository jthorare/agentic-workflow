using System.Net;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Frames.Tests.Views;

/// <summary>
/// #4693 (qa on #4672): "Open that run" on a failed run's card turns off when the run it goes to is gone, while it may hold keyboard focus. Avalonia drops focus from a
/// focused button that goes off (#4682), so the page must put it somewhere that can hold it, or Tab and Esc reach nothing.
/// </summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class WorkflowsOpenThatRunFocusFramesTests : FrameHost
{
    private const string Called = "nightly@1:7";

    // The failed golden with its failed step turned into a 'run_workflow' step whose called run is no longer kept (its read answers 404).
    private async Task<Window> OnTheParentRun()
    {
        var served = Golden("workflow-runs-run", "failed");
        var node = served["nodes"]!.AsArray().Single(n => string.Equals((string?)n!["node"], "agent", StringComparison.Ordinal))!.AsObject();
        node["failure"] = new JsonObject
        {
            ["code"] = "SND-GRAPH-102",
            ["step"] = "Run workflow",
            ["sentence"] = "The run it called failed.",
            ["fixLabel"] = "Open that run",
            ["fixCommand"] = null,
            ["secondaryLabel"] = null,
            ["detail"] = "SND-GRAPH-102: the called run nightly@1:7 failed",
            ["calledRun"] = Called,
        };
        Server.WorkflowAnswers[Slug] = RouteAnswer.Api("workflows-slug", "found");
        Server.WorkflowRunsAnswers[Slug] = RouteAnswer.Api("workflows-slug-runs", "list-three");
        Server.WorkflowRunAnswers[RunId] = new RouteAnswer(HttpStatusCode.OK, served.ToJsonString());
        var found = Golden("workflows-slug", "found");
        found["slug"] = "nightly";
        Server.WorkflowAnswers["nightly"] = new RouteAnswer(HttpStatusCode.OK, found.ToJsonString());
        var (window, shell) = await Connected(width: 1280, height: 1000);
        shell.GoTo(PageId.Workflows);
        await Until(window, () => shell.Workflows.Rows.Count > 0, "the Workflows page never read the list");
        await shell.Workflows.OpenWorkflow(Slug, CancellationToken.None);
        await shell.Workflows.OpenRun(RunId, CancellationToken.None);
        await Until(window, () => Visible(window, "RunFailureOpen"), "the failure card never showed Open that run");
        return window;
    }

    [Fact]
    public Task Focus_does_not_vanish_when_Open_that_run_turns_off_because_the_run_is_gone() => OnUi(async () =>
    {
        var window = await OnTheParentRun();
        var open = Named<Button>(window, "RunFailureOpen");
        Assert.True(open.Focus(NavigationMethod.Tab));

        open.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));   // a keyboard press: the called run's read answers 404, so the button goes off with a note under it
        await Until(window, () => Visible(window, "RunFailureOpenNote") && !open.IsEffectivelyEnabled, "the card never showed the note and turned the button off");

        await Until(window, () => window.FocusManager?.GetFocusedElement() is Control { IsEffectivelyEnabled: true, Focusable: true }, "focus was lost when Open that run went off: nothing on the page has it");
    });
}
