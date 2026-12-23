using System.Diagnostics;
using System.Globalization;
using System.Net;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.ReviewPage;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Frames.Pages.Tests.Views;

/// <summary>
/// A big PR stays cheap (#5525 R2): 200 files of 100 lines (20,000 diff lines) open with only the first files unfolded, and scrolling the page builds a screenful at a time. The test
/// asserts generous ceilings and, when AW_R2_PERF_OUT names a file, appends what it measured (open, scroll, unfold all) for the PR.
/// </summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class ReviewDiffPerfTests : FrameHost
{
    private new const int Files = 200;
    private const int LinesPerFile = 100;
    private const int ScrollStep = 600;

    // why: a step costs the same at any length of diff, so a whole walk of the unfolded page was 690 steps and over a minute on CI. Rows that are never cleared still pass 200 after a few jumps.
    private const int Samples = 60;

    private static ScrollViewer PageScroller(Window window) => window.GetVisualDescendants().OfType<ScrollViewer>().First(s => s.GetVisualDescendants().OfType<Control>().Any(c => c.Name == "ReviewDiffRows"));

    private static int Built(Window window) => window.GetVisualDescendants().OfType<Control>().Count(static c => c.Name == "ReviewDiffLine");

    private static void Report(string line)
    {
        if (Environment.GetEnvironmentVariable("AW_R2_PERF_OUT") is { Length: > 0 } path)
        {
            File.AppendAllText(path, line + "\n");
        }
    }

    private static long Scroll(Window window, double by, out int steps, out int mostBuilt)
    {
        var scroller = PageScroller(window);
        var timer = Stopwatch.StartNew();
        (steps, mostBuilt) = (0, 0);
        for (var y = 0.0; y < scroller.Extent.Height; y += by)
        {
            scroller.Offset = new Vector(0, y);
            Settle(window);
            steps++;
            mostBuilt = Math.Max(mostBuilt, Built(window));
        }

        return timer.ElapsedMilliseconds;
    }

    [Fact]
    public Task A_200_file_20000_line_diff_opens_folded_past_the_budget_and_scrolls_a_screenful_at_a_time() => OnUi(async () =>
    {
        Server.ReviewPageAnswer = new RouteAnswer(HttpStatusCode.OK, ReviewDiffFixture.BigDiff(Files, LinesPerFile));
        var (window, shell) = await Connected(width: 1440, height: 900);
        var timer = Stopwatch.StartNew();

        shell.Navigate(DeepLink.ForReview("acme/api", 2071));
        await Until(window, () => shell.IsReviewPageShown && shell.ReviewPage.State == ReviewPageState.Ready && Visible(window, "ReviewDiffLine"), "the review page never showed its diff");
        Settle(window);
        var open = timer.ElapsedMilliseconds;

        var diff = shell.ReviewPage.Diff;
        var folded = diff.Groups.SelectMany(static g => g.Files).Count(static f => f.IsFolded);
        var scroll = Scroll(window, ScrollStep, out var steps, out var mostBuilt);
        Report(string.Create(CultureInfo.InvariantCulture, $"folded-by-budget: {Files} files, {Files * LinesPerFile} lines; {folded} start folded, {diff.Rows.Count} rows; open {open} ms; scroll the whole page {scroll} ms in {steps} steps of {ScrollStep} px (most lines built at once {mostBuilt})"));

        Assert.Equal(Files - 15, folded);
        Assert.True(open < 15_000, string.Create(CultureInfo.InvariantCulture, $"open took {open} ms"));
        Assert.True(mostBuilt < 200, string.Create(CultureInfo.InvariantCulture, $"{mostBuilt} lines were built at once"));
    });

    [Fact]
    public Task Unfolding_every_file_of_the_same_diff_still_builds_only_the_rows_in_view() => OnUi(async () =>
    {
        Server.ReviewPageAnswer = new RouteAnswer(HttpStatusCode.OK, ReviewDiffFixture.BigDiff(Files, LinesPerFile));
        var (window, shell) = await Connected(width: 1440, height: 900);
        shell.Navigate(DeepLink.ForReview("acme/api", 2071));
        await Until(window, () => shell.IsReviewPageShown && shell.ReviewPage.State == ReviewPageState.Ready && Visible(window, "ReviewDiffLine"), "the review page never showed its diff");
        Settle(window);
        var timer = Stopwatch.StartNew();

        foreach (var file in shell.ReviewPage.Diff.Groups.SelectMany(static g => g.Files))
        {
            file.IsFolded = false;
        }

        Settle(window);
        var unfold = timer.ElapsedMilliseconds;
        var by = Math.Max(ScrollStep, PageScroller(window).Extent.Height / Samples);
        var scroll = Scroll(window, by, out var steps, out var mostBuilt);
        Report(string.Create(CultureInfo.InvariantCulture, $"all-unfolded: {shell.ReviewPage.Diff.Rows.Count} rows; unfold all {unfold} ms; scroll the whole page {scroll} ms in {steps} jumps of {by:F0} px (most lines built at once {mostBuilt})"));

        Assert.True(mostBuilt < 200, string.Create(CultureInfo.InvariantCulture, $"{mostBuilt} lines were built at once"));
    });
}
