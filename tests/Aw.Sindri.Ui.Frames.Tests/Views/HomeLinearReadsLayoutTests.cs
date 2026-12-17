using System.Globalization;
using System.Net;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.Views.Shell;

namespace Aw.Sindri.Ui.Frames.Tests.Views;

/// <summary>
/// #5225, drawn: in the issue's mixed state (nothing needs you, nothing running or queued, the assigned-issues read failed, the changes count kept from an earlier read)
/// Home's Linear changes line shows its words, the cached note and Retry inside the window at 1728 and 1000 px, and an empty Running or Queued card is its header and one line.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class HomeLinearReadsLayoutTests : FrameHost
{
    private const double EmptyCardMax = 36 + 40;   // Size.PanelHeader and one caption line with its 8 px above and below

    private static readonly RouteAnswer _behind = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-API-011", "The views are behind.");

    [Theory]
    [InlineData(1728)]
    [InlineData(1000)]
    public Task The_cached_count_its_note_and_Retry_fit_and_the_empty_cards_are_one_line(double width) => OnUi(async () =>
    {
        Server.NeedsYouView = RouteAnswer.SpecShaped("needs-you", "extra-nothing");
        Server.QueueView = new RouteAnswer(HttpStatusCode.OK, GoldenFiles.SpecShaped("queue", "empty"));
        Server.LinearIssuesAnswer = _behind;
        var (window, shell) = await Connected(s => s.Linear.NewCount == 2, width: width, height: 900);
        Server.LinearSinceAnswer = _behind;
        await shell.RetryLinearNew();
        await Until(window, () => shell.CanRetryLinearNew);
        shell.GoTo(PageId.Home);
        Settle(window);
        FrameFile.Save(window, string.Create(CultureInfo.InvariantCulture, $"h5225-home-linear-mixed-{width:0}"));

        var home = window.GetVisualDescendants().OfType<HomePage>().Single(h => h.IsEffectivelyVisible);
        var link = Named<Button>(home, "LinearNewLink");
        var cached = Named<TextBlock>(home, "LinearNewCached");
        var retry = Named<Button>(home, "LinearNewRetry");
        Assert.Equal((true, true, true), (link.IsEffectivelyVisible, cached.IsEffectivelyVisible, retry.IsEffectivelyVisible));
        Assert.Equal(
            ("Opens Linear: 2 Linear issues with changes not marked seen, cached, last read 12:00", "cached, last read 12:00", "Retry Linear changes"),
            (AutomationProperties.GetName(link), cached.Text, AutomationProperties.GetName(retry)));

        // Nothing is cut: each of the three ends inside the window, and none overlaps the one before it.
        var row = Named<WrapPanel>(home, "LinearNewRow");
        Rect[] boxes = [.. new Control[] { link, cached, retry }.Select(c => new Rect(Assert.NotNull(c.TranslatePoint(default, row)), c.Bounds.Size))];
        Assert.All(boxes, b => Assert.InRange(b.Right, 0, row.Bounds.Width + 0.5));
        Assert.True(Assert.NotNull(row.TranslatePoint(new Point(row.Bounds.Width, 0), window)).X <= window.ClientSize.Width);
        Assert.False(boxes[0].Intersects(boxes[1]) || boxes[1].Intersects(boxes[2]) || boxes[0].Intersects(boxes[2]));

        // An empty group is its header and one line on the card's text column.
        foreach (var (card, line) in new[] { ("RunningPanel", "RunningEmpty"), ("QueuedPanel", "QueuedEmpty") })
        {
            var panel = Named<Border>(home, card);
            var sentence = Named<TextBlock>(home, line);
            Assert.True(sentence.IsEffectivelyVisible);
            Assert.InRange(panel.Bounds.Height, 36, EmptyCardMax);
            Assert.Equal(24, Assert.NotNull(sentence.TranslatePoint(default, panel)).X, precision: 1);
        }

        window.Close();
    });

    [Theory]
    [InlineData(1728)]
    [InlineData(1000)]
    public Task A_refresh_that_answers_leaves_only_the_count(double width) => OnUi(async () =>
    {
        Server.NeedsYouView = RouteAnswer.SpecShaped("needs-you", "extra-nothing");
        var (window, shell) = await Connected(s => s.Linear.NewCount == 2, width: width, height: 900);
        Server.LinearSinceAnswer = _behind;
        await shell.RetryLinearNew();
        await Until(window, () => shell.CanRetryLinearNew);
        Server.LinearSinceAnswer = RouteAnswer.Api("linear-since", "three");

        await shell.RetryLinearNew();
        await Until(window, () => !shell.CanRetryLinearNew);
        shell.GoTo(PageId.Home);
        Settle(window);
        FrameFile.Save(window, string.Create(CultureInfo.InvariantCulture, $"h5225-home-linear-refreshed-{width:0}"));

        var home = window.GetVisualDescendants().OfType<HomePage>().Single(h => h.IsEffectivelyVisible);
        Assert.Equal(
            (true, false, false),
            (Named<Button>(home, "LinearNewLink").IsEffectivelyVisible, Named<TextBlock>(home, "LinearNewCached").IsEffectivelyVisible, Named<Button>(home, "LinearNewRetry").IsEffectivelyVisible));
        Assert.Equal("Opens Linear: 2 Linear issues with changes not marked seen", AutomationProperties.GetName(Named<Button>(home, "LinearNewLink")));
        window.Close();
    });
}
