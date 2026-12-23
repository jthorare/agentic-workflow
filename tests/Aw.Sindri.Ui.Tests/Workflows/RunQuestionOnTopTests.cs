using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>A waiting run shows its question above the graph, once, and a short graph takes only the height it needs (issue 5901).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class RunQuestionOnTopTests : FrameHost
{
    private static List<TextBox> AnswerBoxes(Window window) =>
        [.. window.GetVisualDescendants().OfType<TextBox>().Where(static b => b.IsEffectivelyVisible && string.Equals(b.Name, "StepAnswerBox", StringComparison.Ordinal))];

    private static double Top(Visual what, Visual within) => what.TranslatePoint(default, within)!.Value.Y;

    [Fact]
    public Task The_question_is_above_the_graph_with_one_set_of_controls_and_keeps_typed_text() => OnUi(async () =>
    {
        Server.WorkflowAnswers[Slug] = RouteAnswer.Api("workflows-slug", "found");
        Server.WorkflowRunsAnswers[Slug] = RouteAnswer.Api("workflows-slug-runs", "list-three");
        var run = JsonNode.Parse(RouteAnswer.Api("workflow-runs-run", "finished").Body)!;
        var row = run["nodes"]!.AsArray().First(static n => string.Equals(n!["node"]!.GetValue<string>(), "agent", StringComparison.Ordinal))!;
        row["status"] = "waiting";
        row["question"] = new JsonObject { ["question"] = "Ship?", ["choices"] = new JsonArray("yes", "no"), ["ask"] = 7, ["freeText"] = true };
        Server.WorkflowRunAnswers[RunId] = new RouteAnswer(System.Net.HttpStatusCode.OK, run.ToJsonString());
        var (window, shell) = await Connected(width: 1700, height: 1050);
        shell.GoTo(PageId.Workflows);
        await Until(window, () => shell.Workflows.Rows.Count > 0, "the Workflows page never read the list");

        await shell.Workflows.OpenWorkflow(Slug, TestContext.Current.CancellationToken);
        await shell.Workflows.OpenRun(RunId, TestContext.Current.CancellationToken);
        await Until(window, () => AnswerBoxes(window).Count > 0, "the question never showed");
        Settle(window);

        var box = Assert.Single(AnswerBoxes(window));
        var graph = Named<Border>(window, "RunPanel");
        Assert.True(graph.IsEffectivelyVisible);
        Assert.True(Top(box, window) < Top(graph, window), "the answer box is above the graph");
        Assert.True(graph.Bounds.Height < 320, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"a short graph is only as tall as its steps need, not {graph.Bounds.Height}"));

        Assert.True(box.Focus());
        box.Text = "half typed";
        (box.CaretIndex, box.SelectionStart, box.SelectionEnd) = (4, 2, 4);

        for (var read = 0; read < 2; read++)
        {
            await shell.Workflows.RetryRun(TestContext.Current.CancellationToken);
            Settle(window);
        }

        var after = Assert.Single(AnswerBoxes(window));
        Assert.Same(box, after);
        Assert.True(after.IsFocused, "the box keeps the keyboard");
        Assert.Equal(("half typed", 4, 2, 4), (after.Text, after.CaretIndex, after.SelectionStart, after.SelectionEnd));
    });
}
