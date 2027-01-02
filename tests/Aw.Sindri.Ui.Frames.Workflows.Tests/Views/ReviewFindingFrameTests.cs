using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Tests.ReviewPage;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Frames.Workflows.Tests.Views;

/// <summary>A review's finding is a row of the virtualized diff, drawn under the line it names (issue 6742).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class ReviewFindingFrameTests : FrameHost
{
    private const string Line = "src/Api/A/A.Core/X.cs:+12";

    [Fact]
    public Task A_finding_row_draws_under_its_line() => OnUi(async () =>
    {
        Server.ReviewPageAnswer = new(System.Net.HttpStatusCode.OK, ReviewPageFixture.Golden("full").ToJsonString());
        ReviewFindingsRun.Serve(Server, "succeeded", findings: ReviewFindingsRun.Finding("src/Api/A/A.Core/X.cs", 12, "blocking", "Loses data."));
        var (window, shell) = await Connected(width: 1440, height: 900);

        shell.Navigate(DeepLink.ForReview("acme/api", 2071));
        await Until(window, () => shell.IsReviewPageShown && Visible(window, "ReviewFinding"), "the finding never drew");

        var finding = window.GetVisualDescendants().OfType<Control>().First(static c => string.Equals(c.Name, "ReviewFinding", StringComparison.Ordinal));
        var line = window.GetVisualDescendants().OfType<Control>().First(static c => string.Equals(c.Name, "ReviewDiffLine", StringComparison.Ordinal) && string.Equals(c.Tag as string, Line, StringComparison.Ordinal));
        // the served page has a review thread on the same line: it stands first, the finding under it
        var thread = window.GetVisualDescendants().OfType<Control>().First(static c => string.Equals(c.Name, "ReviewDiffRows", StringComparison.Ordinal))
            .GetVisualDescendants().OfType<Control>().First(static c => string.Equals(c.Name, "ReviewThreadHeader", StringComparison.Ordinal));
        double Top(Control control) => control.TranslatePoint(default, window)!.Value.Y;
        var under = Top(thread) - Top(line);

        Assert.True(under > 0 && under <= line.Bounds.Height + 16, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"the thread drew {under} below its line"));
        Assert.True(Top(finding) > Top(thread), "the finding drew above the thread");
        Assert.Equal("Blocking finding, src/Api/A/A.Core/X.cs:12: Loses data.", ((ReviewFindingViewModel)finding.DataContext!).AutomationName);
        var note = window.GetVisualDescendants().OfType<TextBlock>().First(static c => string.Equals(c.Name, "ReviewFileFindings", StringComparison.Ordinal) && c.IsEffectivelyVisible);
        Assert.Equal("1 finding", note.Text);
    });

    [Fact]
    public Task Findings_that_arrive_leave_the_lines_being_read_where_they_are() => OnUi(async () =>
    {
        // one long file, so every row in view belongs to the file that gets a finding
        Server.ReviewPageAnswer = new(System.Net.HttpStatusCode.OK, ReviewPageFixture.BigDiff(1, 200));
        var (window, shell) = await Connected(width: 1440, height: 500);
        shell.Navigate(DeepLink.ForReview("acme/api", 2071));
        await Until(window, () => shell.IsReviewPageShown && Visible(window, "ReviewDiffLine"), "the diff never drew");
        var scroller = window.GetVisualDescendants().OfType<Control>().First(static c => string.Equals(c.Name, "ReviewFindings", StringComparison.Ordinal)).FindAncestorOfType<ScrollViewer>()!;
        scroller.Offset = new Vector(0, 1500);
        await Until(window, () => FirstInView(window, scroller) is { } seen && !seen.EndsWith(":+1", StringComparison.Ordinal), "the page never scrolled");
        var line = FirstInView(window, scroller)!;
        var before = TopOf(window, line);

        // one finding above the lines being read, one listed above the diff
        var path = line[..line.LastIndexOf(':')];
        ReviewFindingsRun.Serve(
            Server,
            "succeeded",
            findings: [ReviewFindingsRun.Finding(path, 2, "blocking", "Loses data."), ReviewFindingsRun.Finding(path: null, line: null, "issue", "No place.")]);
        await shell.ReviewPage.Findings.Review(TestContext.Current.CancellationToken);
        await Until(window, () => window.GetVisualDescendants().OfType<Control>().Any(static c => string.Equals(c.Name, "ReviewFindingAbove", StringComparison.Ordinal)), "the finding was never listed");

        Assert.InRange(TopOf(window, line) - before, -1, 1);
    });

    [Fact]
    public Task Findings_that_arrive_below_a_button_in_view_grow_downward_and_do_not_scroll() => OnUi(async () =>
    {
        Server.ReviewPageAnswer = new(System.Net.HttpStatusCode.OK, ReviewPageFixture.BigDiff(1, 200));
        var (window, shell) = await Connected(width: 1440, height: 700);
        shell.Navigate(DeepLink.ForReview("acme/api", 2071));
        await Until(window, () => shell.IsReviewPageShown && Visible(window, "ReviewDiffLine"), "the diff never drew");
        var button = window.GetVisualDescendants().OfType<Control>().First(static c => string.Equals(c.Name, "ReviewThisChange", StringComparison.Ordinal));
        var scroller = button.FindAncestorOfType<ScrollViewer>()!;
        double Below(Control control) => control.TranslatePoint(default, window)!.Value.Y - scroller.TranslatePoint(default, window)!.Value.Y;
        scroller.Offset = new Vector(0, scroller.Offset.Y + Below(button) - 10);
        await Until(window, () => Math.Abs(Below(button) - 10) < 2, "the page never scrolled");
        var before = scroller.Offset.Y;

        ReviewFindingsRun.Serve(
            Server,
            "succeeded",
            findings: [.. Enumerable.Range(1, 8).Select(static i => ReviewFindingsRun.Finding(path: null, line: null, "issue", string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Listed {i}.")))]);
        await shell.ReviewPage.Findings.Review(TestContext.Current.CancellationToken);
        await Until(window, () => window.GetVisualDescendants().OfType<Control>().Any(static c => string.Equals(c.Name, "ReviewFindingAbove", StringComparison.Ordinal)), "the finding was never listed");

        Assert.InRange(scroller.Offset.Y - before, -1, 1);
        var status = window.GetVisualDescendants().OfType<Control>().First(static c => string.Equals(c.Name, "ReviewRunStatus", StringComparison.Ordinal));
        Assert.InRange(Below(status), 0, scroller.Viewport.Height);
    });

    private static IEnumerable<Control> Lines(Window window) =>
        window.GetVisualDescendants().OfType<Control>().Where(static c => string.Equals(c.Name, "ReviewDiffLine", StringComparison.Ordinal) && c.IsEffectivelyVisible);

    // The key of the topmost diff line inside the scroller's viewport.
    private static string? FirstInView(Window window, ScrollViewer scroller)
    {
        var top = scroller.TranslatePoint(default, window)!.Value.Y;
        return Lines(window).Where(c => c.TranslatePoint(default, window)!.Value.Y >= top).OrderBy(c => c.TranslatePoint(default, window)!.Value.Y).FirstOrDefault()?.Tag as string;
    }

    // Where a diff line is in the window; far off when its row is gone.
    private static double TopOf(Window window, string key) =>
        Lines(window).FirstOrDefault(c => string.Equals(c.Tag as string, key, StringComparison.Ordinal))?.TranslatePoint(default, window)!.Value.Y ?? double.MaxValue;
}
