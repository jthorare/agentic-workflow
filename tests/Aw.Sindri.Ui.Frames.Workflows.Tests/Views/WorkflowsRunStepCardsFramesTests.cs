using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Frames.Workflows.Tests.Views;

/// <summary>#3682 items 3 and 4: on the run page a failed step's card has an Edit step button that opens the sheet on it, and a notification step's card draws what it sent and where.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class WorkflowsRunStepCardsFramesTests : FrameHost
{
    [Fact]
    public Task A_failed_step_has_Edit_step_that_opens_its_sheet_and_a_notification_card_shows_what_it_sent() => OnUi(async () =>
    {
        var workflow = Golden("workflows-slug", "found");
        workflow["spec"]!["nodes"]![0]!["type"] = "notify";   // "start" is the notification
        Server.WorkflowAnswers[Slug] = new RouteAnswer(System.Net.HttpStatusCode.OK, workflow.ToJsonString());
        Server.WorkflowRunsAnswers[Slug] = RouteAnswer.Api("workflows-slug-runs", "list-three");
        Server.WorkflowBlocksAnswer = RouteAnswer.Api("workflows-blocks", "listed");
        var run = Golden("workflow-runs-run", "finished");
        JsonNode Served(string node) => run["nodes"]!.AsArray().Single(n => string.Equals((string?)n!["node"], node, StringComparison.Ordinal))!;   // the served nodes follow graph order (start, agent): find them by name
        Served("agent")["status"] = "failed";
        Served("agent")["error"] = "boom";
        Served("start")["input"] = new JsonObject { ["title"] = "Drifted", ["body"] = "3 repos drifted" };
        Served("start")["output"] = new JsonObject();
        Server.WorkflowRunAnswers[RunId] = new RouteAnswer(System.Net.HttpStatusCode.OK, run.ToJsonString());
        var (window, shell) = await Connected(width: 1280, height: 1400);
        shell.GoTo(PageId.Workflows);
        await Until(window, () => shell.Workflows.Rows.Count > 0, "the Workflows page never read the list");
        await shell.Workflows.OpenWorkflow(Slug, CancellationToken.None);
        await Until(window, () => shell.Workflows.Runs.Graph is not null, "the graph never showed");
        await shell.Workflows.OpenRun(RunId, CancellationToken.None);
        await Until(window, () => Visible(window, "RunGroups") && shell.Workflows.Run.Groups.Count > 0, "the run never showed");
        Settle(window);

        // every step card has a NotificationSent panel (hidden unless it is a notification): one of them must show
        Assert.Contains(window.GetVisualDescendants().OfType<Control>(), c => c.Name == "NotificationSent" && c.IsEffectivelyVisible);
        var edit = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "EditFailedStep" && b.IsEffectivelyVisible);   // every step card has one: only the failed step's shows
        Assert.True(edit.IsEffectivelyVisible);
        Assert.Equal("Edit step", edit.Content);
        await shell.Workflows.Run.Groups.Single(g => g.Node == "agent").Runs[0].EditStep(CancellationToken.None);
        await Until(window, () => shell.Workflows.IsSettingsOpen && Visible(window, "EditorSheet"), "Edit step never opened the sheet");
    });

    [Fact]
    public Task An_ended_agent_step_draws_its_last_message_above_its_input() => OnUi(async () =>
    {
        const string said = "The export can go out as CSV or as JSON.\n\nWhich one do you want?\n- CSV opens in a spreadsheet\n- JSON keeps the nested fields";
        Server.WorkflowAnswers[Slug] = RouteAnswer.Api("workflows-slug", "found");
        Server.WorkflowRunsAnswers[Slug] = RouteAnswer.Api("workflows-slug-runs", "list-three");
        Server.WorkflowRunAnswers[RunId] = RouteAnswer.Api("workflow-runs-run", "finished");
        Server.StepMessageAnswers[RunId + " agent 0"] = new RouteAnswer(System.Net.HttpStatusCode.OK, new JsonObject { ["state"] = "said", ["node"] = "agent", ["item"] = 0, ["text"] = said, ["cut"] = false }.ToJsonString());
        var (window, shell) = await Connected(width: 1280, height: 1000);
        shell.GoTo(PageId.Workflows);
        await Until(window, () => shell.Workflows.Rows.Count > 0, "the Workflows page never read the list");
        await shell.Workflows.OpenWorkflow(Slug, CancellationToken.None);
        await shell.Workflows.OpenRun(RunId, CancellationToken.None);
        await Until(window, () => Visible(window, "StepLastMessageText"), "the message never showed");
        Settle(window);

        var text = window.GetVisualDescendants().OfType<SelectableTextBlock>().Single(static t => t.Name == "StepLastMessageText" && t.IsEffectivelyVisible);
        Assert.Equal(said, text.Text);
        var input = window.GetVisualDescendants().OfType<TextBlock>().First(static t => t.Text == "Input" && t.IsEffectivelyVisible);
        Assert.True(text.TranslatePoint(default, window)!.Value.Y < input.TranslatePoint(default, window)!.Value.Y);
        FrameFile.Save(window, "run-last-message");

        shell.Workflows.Run.Groups.Single(static g => g.Node == "agent").Runs[0].LastMessage = null;
        Settle(window);
        FrameFile.Save(window, "run-without-message");
    });
}
