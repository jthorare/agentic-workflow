using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.Theme;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Frames.Workflows.Tests.Views;

/// <summary>The header of one workflow with a long name (#2807): at text scale 1.3 and 1000 px wide the title ends in an ellipsis inside the window, keeps its full text as a tooltip, and the "Workflows" crumb keeps its width.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class WorkflowHeaderLayoutTests : FrameHost
{
    private const string LongSlug = "waiting-on-review-then-post-the-summary-to-the-channel-and-wait-again";

    // The served workflow with no active revision: its header shows the "Off" chip beside the title.
    private static RouteAnswer Off()
    {
        var json = GoldenFiles.Node("workflows-slug", "found");
        json["activeRevision"] = null;
        return new RouteAnswer(System.Net.HttpStatusCode.OK, json.ToJsonString());
    }

    [Fact]
    public Task A_long_title_ends_in_an_ellipsis_inside_the_window_and_the_crumb_keeps_its_width() => OnUi(async () =>
    {
        Server.WorkflowAnswers[LongSlug] = Off();   // the header chip shows only for a workflow that is off (#3684)
        Server.WorkflowRunsAnswers[LongSlug] = RouteAnswer.Api("workflows-slug-runs", "list-three");
        var (window, shell) = await Connected(width: 1000, height: 900);
        shell.GoTo(PageId.Workflows);
        await Until(window, () => shell.Workflows.Rows.Count > 0, "the Workflows page never read the list");
        var resources = Application.Current!.Resources;
        TextScale.Apply(resources, 1.3);
        try
        {
            await shell.Workflows.OpenWorkflow(LongSlug, TestContext.Current.CancellationToken);
            await Until(window, () => Visible(window, "WorkflowsBack") && Visible(window, "RunNow"), "the workflow's page never showed");
            Settle(window);

            var back = Named<Button>(window, "WorkflowsBack");
            var title = Named<TextBlock>(window, "WorkflowsTitle");
            Assert.Equal(TextTrimming.CharacterEllipsis, title.TextTrimming);
            Assert.Equal(LongSlug, ToolTip.GetTip(title));
            Assert.True(title.TextLayout.TextLines.Any(l => l.HasCollapsed), "the long title was not shortened");
            Assert.True(title.TranslatePoint(new Point(title.Bounds.Width, 0), window)!.Value.X <= window.Bounds.Width, "the title runs past the window");
            var shown = back.Bounds.Width;
            back.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var natural = back.DesiredSize.Width - back.Margin.Left - back.Margin.Right;
            Assert.True(shown >= natural - 0.5, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"the crumb shrank from {natural} to {shown}"));
            Settle(window);
            Assert.False(Visible(window, "WorkflowsHead"), "the list's counts show on a workflow's page");
            Assert.True(Visible(window, "WorkflowsState"), "the workflow's own state does not show");
            Assert.Equal(shell.Workflows.DetailChipWord, Named<StateChipView>(window, "WorkflowsState").Word);   // the header state is a chip now (#3684): it shows the state word
        }
        finally
        {
            TextScale.Apply(resources, 1.0);
        }
    });

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.3)]
    public Task A_long_title_trims_and_the_state_stays_inside_the_header(double scale) => OnUi(async () =>
    {
        Server.WorkflowAnswers[LongSlug] = Off();   // the header chip shows only for a workflow that is off (#3684)
        Server.WorkflowRunsAnswers[LongSlug] = RouteAnswer.Api("workflows-slug-runs", "list-three");
        var (window, shell) = await Connected(width: 1000, height: 900);
        shell.GoTo(PageId.Workflows);
        await Until(window, () => shell.Workflows.Rows.Count > 0, "the Workflows page never read the list");
        var resources = Application.Current!.Resources;
        TextScale.Apply(resources, scale);
        try
        {
            await shell.Workflows.OpenWorkflow(LongSlug, TestContext.Current.CancellationToken);
            await Until(window, () => Visible(window, "WorkflowsBack") && Visible(window, "WorkflowsState"), "the workflow's page never showed");
            Settle(window);

            var title = Named<TextBlock>(window, "WorkflowsTitle");
            var state = Named<StateChipView>(window, "WorkflowsState");
            var region = Named<Grid>(window, "WorkflowsHeadRegion");
            Assert.True(title.TextLayout.TextLines.Any(l => l.HasCollapsed), "the long title was not shortened");
            var stateRight = state.TranslatePoint(new Point(state.Bounds.Width, 0), window)!.Value.X;
            var regionRight = region.TranslatePoint(new Point(region.Bounds.Width, 0), window)!.Value.X;
            Assert.True(stateRight <= regionRight + 0.5, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"the state ends at {stateRight}, past the header's right edge {regionRight}"));
            // DesiredSize includes the state's 12 px left margin and Bounds does not.
            Assert.True(state.Bounds.Width >= state.DesiredSize.Width - state.Margin.Left - state.Margin.Right - 0.5, "the state is clipped");
        }
        finally
        {
            TextScale.Apply(resources, 1.0);
        }
    });
}
