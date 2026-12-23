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

    // why: the walk of the whole unfolded page is 690 steps and took up to 85 s on CI in one test, so each test walks one stretch of it.
    private const int Parts = 5;

    /// <summary>One case per stretch of the walk.</summary>
    public static TheoryData<int> EveryPart => [.. Enumerable.Range(0, Parts)];

    private static ScrollViewer PageScroller(Window window) => window.GetVisualDescendants().OfType<ScrollViewer>().First(s => s.GetVisualDescendants().OfType<Control>().Any(c => c.Name == "ReviewDiffRows"));

    private static int Built(Window window) => window.GetVisualDescendants().OfType<Control>().Count(static c => c.Name == "ReviewDiffLine");

    private static void Report(string line)
    {
        if (Environment.GetEnvironmentVariable("AW_R2_PERF_OUT") is { Length: > 0 } path)
        {
            File.AppendAllText(path, line + "\n");
        }
    }

    /// <summary>The stretches the scroll positions 0 to <paramref name="positions"/> are cut into, each from its first position up to, not including, the next one's.</summary>
    private static (int From, int To)[] Stretches(int positions) => [.. Enumerable.Range(0, Parts).Select(i => (i * positions / Parts, (i + 1) * positions / Parts))];

    // Scrolls the positions from "from" up to "to" (null: the page's end, as it is while scrolling), one step each.
    private static long Scroll(Window window, int from, int? to, out int steps, out int mostBuilt)
    {
        var scroller = PageScroller(window);
        var timer = Stopwatch.StartNew();
        (steps, mostBuilt) = (0, 0);
        for (var i = from; to is { } end ? i < end : i * (double)ScrollStep < scroller.Extent.Height; i++)
        {
            scroller.Offset = new Vector(0, i * (double)ScrollStep);
            Settle(window);
            steps++;
            mostBuilt = Math.Max(mostBuilt, Built(window));
        }

        return timer.ElapsedMilliseconds;
    }

    [Fact]
    public Task A_200_file_20000_line_diff_opens_folded_past_the_budget_and_scrolls_a_screenful_at_a_time() => OnUi(async () =>
    {
        Server.ReviewPageAnswer = new RouteAnswer(HttpStatusCode.OK, ReviewPageFixture.BigDiff(Files, LinesPerFile));
        var (window, shell) = await Connected(width: 1440, height: 900);
        var timer = Stopwatch.StartNew();

        shell.Navigate(DeepLink.ForReview("acme/api", 2071));
        await Until(window, () => shell.IsReviewPageShown && shell.ReviewPage.State == ReviewPageState.Ready && Visible(window, "ReviewDiffLine"), "the review page never showed its diff");
        Settle(window);
        var open = timer.ElapsedMilliseconds;

        var diff = shell.ReviewPage.Diff;
        var folded = diff.Groups.SelectMany(static g => g.Files).Count(static f => f.IsFolded);
        var scroll = Scroll(window, from: 0, to: null, out var steps, out var mostBuilt);
        Report(string.Create(CultureInfo.InvariantCulture, $"folded-by-budget: {Files} files, {Files * LinesPerFile} lines; {folded} start folded, {diff.Rows.Count} rows; open {open} ms; scroll the whole page {scroll} ms in {steps} steps of {ScrollStep} px (most lines built at once {mostBuilt})"));

        Assert.Equal(Files - 15, folded);
        Assert.True(open < 15_000, string.Create(CultureInfo.InvariantCulture, $"open took {open} ms"));
        Assert.True(mostBuilt < 200, string.Create(CultureInfo.InvariantCulture, $"{mostBuilt} lines were built at once"));
    });

    [Theory]
    [MemberData(nameof(EveryPart))]
    public Task Unfolding_every_file_of_the_same_diff_still_builds_only_the_rows_in_view(int part) => OnUi(async () =>
    {
        Server.ReviewPageAnswer = new RouteAnswer(HttpStatusCode.OK, ReviewPageFixture.BigDiff(Files, LinesPerFile));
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
        var positions = (int)Math.Ceiling(PageScroller(window).Extent.Height / ScrollStep);
        var stretches = Stretches(positions);
        Assert.Equal(0, stretches[0].From);
        Assert.All(stretches.Zip(stretches.Skip(1)), static pair => Assert.Equal(pair.First.To, pair.Second.From));
        Assert.Equal(positions, stretches[^1].To);

        // The last stretch runs to the page's end as it is by then, so a page that grew while scrolling is still walked to the bottom.
        var (from, to) = stretches[part];
        var scroll = Scroll(window, from, part == Parts - 1 ? null : to, out var steps, out var mostBuilt);
        Report(string.Create(CultureInfo.InvariantCulture, $"all-unfolded part {part}: {shell.ReviewPage.Diff.Rows.Count} rows; unfold all {unfold} ms; positions {from} to {from + steps} of {positions} in {scroll} ms (most lines built at once {mostBuilt})"));

        Assert.True(mostBuilt < 200, string.Create(CultureInfo.InvariantCulture, $"{mostBuilt} lines were built at once"));
    });
}
