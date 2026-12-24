using System.Globalization;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Frames.Workflows.Tests.Views;

/// <summary>#4679: a long failure sentence in a run's Result cell stays inside the row at 1000 and 1280 wide; the cell's tip and the row's accessible name hold the whole sentence.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class WorkflowsRunsResultFitFramesTests : FrameHost
{
    private const string Sentence = "The run it called failed. A step didn't start: the run used its whole token budget.";   // wider than the Result column at 1000

    private async Task<Window> Opened(double width)
    {
        var started = Clock.GetUtcNow() - TimeSpan.FromMinutes(22);
        var run = new JsonObject
        {
            ["id"] = "morning-check@2:1",
            ["revision"] = 2,
            ["status"] = "failed",
            ["trigger"] = "manual",
            ["startedAt"] = started.ToString("O", CultureInfo.InvariantCulture),
            ["endedAt"] = started.AddSeconds(10).ToString("O", CultureInfo.InvariantCulture),
            ["error"] = Sentence,
            ["seconds"] = 10,
            ["result"] = Sentence,
        };
        Server.WorkflowRunsAnswers[Slug] = new RouteAnswer(System.Net.HttpStatusCode.OK, new JsonObject { ["slug"] = Slug, ["runs"] = new JsonArray(run) }.ToJsonString());
        var (window, shell) = await Connected(width: width, height: 900);
        shell.GoTo(PageId.Workflows);
        await Until(window, () => shell.Workflows.Rows.Count > 0, "the Workflows page never read the list");
        await shell.Workflows.OpenWorkflow(Slug, CancellationToken.None);
        await Until(window, () => shell.Workflows.Runs.Rows.Count == 1 && Visible(window, "RunRows"), "the runs never showed");
        Settle(window);
        return window;
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(1280)]
    public Task A_long_result_ends_inside_its_row_and_its_tip_holds_the_sentence(double width) => OnUi(async () =>
    {
        var window = await Opened(width);

        var row = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "RunRow" && b.IsEffectivelyVisible);
        var result = row.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "RunResult" && t.IsEffectivelyVisible);
        var resultRight = result.TranslatePoint(new Point(result.Bounds.Width, 0), row)!.Value.X;

        Assert.True(resultRight <= row.Bounds.Width + 0.5, string.Create(CultureInfo.InvariantCulture, $"the Result cell ends at x={resultRight} in a {row.Bounds.Width} px row: the row cuts it with no ellipsis"));
        Assert.Equal(Sentence, result.Text);
        Assert.Equal(Sentence, ToolTip.GetTip(result));
        Assert.Contains(Sentence, AutomationProperties.GetName(row), StringComparison.Ordinal);
    });
}
