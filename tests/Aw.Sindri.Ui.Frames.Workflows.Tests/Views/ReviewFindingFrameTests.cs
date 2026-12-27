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
        var under = finding.TranslatePoint(default, window)!.Value.Y - line.TranslatePoint(default, window)!.Value.Y;

        Assert.True(under > 0 && under <= line.Bounds.Height + 16, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"the finding drew {under} below its line"));
        Assert.Equal("Blocking finding, src/Api/A/A.Core/X.cs:12: Loses data.", ((ReviewFindingViewModel)finding.DataContext!).AutomationName);
        var note = window.GetVisualDescendants().OfType<TextBlock>().First(static c => string.Equals(c.Name, "ReviewFileFindings", StringComparison.Ordinal) && c.IsEffectivelyVisible);
        Assert.Equal("1 finding", note.Text);
    });
}
