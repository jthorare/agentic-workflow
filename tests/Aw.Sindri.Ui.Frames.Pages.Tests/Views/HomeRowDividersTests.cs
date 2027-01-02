using System.Globalization;
using System.Net;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.NeedsYou;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.NeedsYou;
using Aw.Sindri.Ui.Views.Queue;
using Aw.Sindri.Ui.Views.Shell;

namespace Aw.Sindri.Ui.Frames.Pages.Tests.Views;

/// <summary>Where Home draws its lines (#6592): a failed-run heading is under the line that starts its group, and a workflow run is drawn as a row like the queued items.</summary>
[Lane(TestLane.Integration)]
public sealed class HomeRowDividersTests : FrameHost
{
#pragma warning disable MA0136 // a raw string with line ends is the readable form of this JSON
    private const string TwoRuns = """
        {"workflows":[{"slug":"morning-check","name":"Morning check","activeRevision":1,"latestRevision":1,"changedBy":"owner","changedAt":"2026-01-01T00:00:00Z",
          "recent":[{"run":"morning-check@1:2","status":"running","startedAt":"2026-01-01T00:00:00Z","seconds":null},
                    {"run":"morning-check@1:1","status":"running","startedAt":"2026-01-01T00:00:00Z","seconds":null}]}]}
        """;
#pragma warning restore MA0136

    private static NeedsYouEntry Failed(string workflow, int occurrence)
    {
        var run = string.Create(CultureInfo.InvariantCulture, $"{workflow}@1:{occurrence}");
        return new NeedsYouEntry("run-failed:" + run, NeedsYouUrgency.Colour)
        {
            Kind = "run-failed",
            Title = "Run of " + workflow + " failed",
            Label = "workflow · run failed",
            Subject = new NeedsYouSubject("workflow-run", string.Create(CultureInfo.InvariantCulture, $"{workflow}.1:{occurrence}")),
        };
    }

    private static double Top(Visual shown, Visual within) => shown.TranslatePoint(default, within)!.Value.Y;

    // The y of every line a border draws along its top edge.
    private static List<double> Lines(Visual within) =>
        [.. within.GetVisualDescendants().OfType<Border>()
            .Where(static b => b is { IsEffectivelyVisible: true, BorderThickness.Top: > 0, BorderBrush: ISolidColorBrush { Color.A: > 0 } } && (b.Classes.Contains("item-row") || b.Name == "NeedsYouGroupHead"))
            .Select(b => Top(b, within))];

    private static TextBlock Shown(Visual within, string text) => within.GetVisualDescendants().OfType<TextBlock>().First(t => t.IsEffectivelyVisible && t.Text == text);

    private async Task<(ShellWindow Window, ShellViewModel Shell)> WithRuns()
    {
        Server.RunningRunsAnswer = new RouteAnswer(HttpStatusCode.OK, TwoRuns);
        Server.WorkflowAnswers["morning-check"] = RouteAnswer.Api("workflows-slug", "found");
        Server.WorkflowRunsAnswers["morning-check"] = RouteAnswer.Api("workflows-slug-runs", "list-three");
        Server.WorkflowRunAnswers["morning-check@1:2"] = RouteAnswer.Api("workflow-runs-run", "finished");
        return await Connected(static s => s.Queue.RunRows.Count == 2 && s.Queue.QueuedRows.Count > 0, width: 1440, height: 900);
    }

    // Each list entry's own row frame.
    private static List<Border> Frames(Visual window, string list) =>
        [.. Named<ItemsControl>(window, list).GetVisualDescendants().OfType<Border>().Where(static b => b.IsEffectivelyVisible && b.Classes.Contains("item-row"))];

    [Fact]
    public Task A_failed_run_heading_sits_under_the_line_that_starts_its_group() => OnUi(async () =>
    {
        Motion.Set(reduce: true);   // why: a row that slides in moves its line for 180 ms
        var (window, shell) = await Connected(width: 1440, height: 900);
        shell.ShowNeedsYou(new NeedsYouFeed([NeedsYouRows.Park(), Failed("check-packages", 2), Failed("check-packages", 1), Failed("nightly-fix", 1)], ""));
        Settle(window);
        Frame(window, "home-failed-run-groups", prefix: "");

        var list = Named<ItemsControl>(window, "NeedsYouRows");
        var rows = list.GetVisualDescendants().OfType<NeedsYouRow>().Where(static r => r.IsEffectivelyVisible).ToList();
        Assert.Equal(4, rows.Count);
        var lines = Lines(list);
        Assert.Equal(4, lines.Count);   // one above each row or its group, none more
        foreach (var (heading, row) in new[] { ("check-packages · 2 failed runs", 1), ("nightly-fix · 1 failed run", 3) })
        {
            var text = Top(Shown(list, heading), list);
            Assert.DoesNotContain(lines, y => y > text && y <= Top(rows[row], list) + 1);
            Assert.Contains(lines, y => y >= Top(rows[row - 1], list) + rows[row - 1].Bounds.Height - 1 && y < text);
        }

        Assert.Contains(lines, y => Math.Abs(y - Top(rows[2], list)) < 1);   // the group's second run keeps the line between the two
    });

    [Fact]
    public Task A_selected_row_under_a_heading_keeps_its_selection_edge() => OnUi(async () =>
    {
        Motion.Set(reduce: true);   // why: a row that slides in moves its line for 180 ms
        var (window, shell) = await Connected(width: 1440, height: 900);
        shell.ShowNeedsYou(new NeedsYouFeed([NeedsYouRows.Park(), Failed("check-packages", 1)], ""));
        shell.SelectNeedsYouRow("run-failed:check-packages@1:1");
        Settle(window);

        var frame = Frames(window, "NeedsYouRows")[1];

        Assert.Contains("selected", frame.Classes, StringComparer.Ordinal);
        Assert.Equal(2, frame.BorderThickness.Left);
        Assert.True(frame.BorderBrush is ISolidColorBrush { Color.A: > 0 });
    });

    [Fact]
    public Task A_running_workflow_run_is_drawn_as_a_row_like_a_queued_item() => OnUi(async () =>
    {
        var (window, _) = await WithRuns();
        Frame(window, "home-running-and-queued", prefix: "");

        var runs = Frames(window, "RunningRuns");
        var queued = Named<ItemsControl>(window, "QueuedRows").GetVisualDescendants().OfType<CompactItemRow>().First();
        var item = Frames(window, "QueuedRows")[0];
        Assert.Equal(2, runs.Count);
        Assert.All(runs, run =>
        {
            Assert.Equal((item.BorderThickness, item.CornerRadius, item.Padding), (run.BorderThickness, run.CornerRadius, run.Padding));
            Assert.Equal(item.Bounds.Width, run.Bounds.Width);
            Assert.Equal(item.TranslatePoint(default, window)!.Value.X, run.TranslatePoint(default, window)!.Value.X);
        });
        Assert.Equal(Top(runs[0], window) + runs[0].Bounds.Height, Top(runs[1], window), 0.5);   // no gap between two rows
        Assert.Equal(Shown(queued, ((ViewModels.Queue.ItemRowViewModel)queued.DataContext!).Title).TranslatePoint(default, window)!.Value.X, Shown(runs[0], "Morning check").TranslatePoint(default, window)!.Value.X, 0.5);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task A_running_workflow_run_opens_from_a_click_beside_its_name_and_from_Enter(bool click) => OnUi(async () =>
    {
        var (window, shell) = await WithRuns();
        var row = Assert.IsType<Border>(Frames(window, "RunningRuns").FirstOrDefault());

        if (click)
        {
            var beside = row.TranslatePoint(new Point(row.Bounds.Width - 12, row.Bounds.Height / 2), window)!.Value;
            window.MouseDown(beside, MouseButton.Left);
            window.MouseUp(beside, MouseButton.Left);
        }
        else
        {
            Assert.True(row.Focus(NavigationMethod.Tab));
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, keySymbol: null);
        }

        await Until(window, () => shell.Workflows.IsRun, "the row never opened its run");
        Assert.Equal("morning-check@1:2", shell.Workflows.Run.Id);
    });
}
