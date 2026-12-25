using System.Globalization;
using System.Net;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using static Aw.Sindri.Ui.Rendering.Tests.Views.RealFontFit;

namespace Aw.Sindri.Ui.Rendering.Tests.Views;

/// <summary>
/// Real-font canaries at the 1,000 px window minimum and text scale 1.3 (#2817): Work chips keep their descenders inside
/// their height, Home queued ages fit without clipping, Context Files columns keep a gap, and Reviews headers keep a gap.
/// </summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class TextScaleFitTests : FrameHost
{
    private static void AssertFitsHeight(TemplatedControl host, string label)
    {
        var text = host.GetVisualDescendants().OfType<TextBlock>().First(t => t.IsEffectivelyVisible);
        var top = text.TranslatePoint(default, host)!.Value.Y;   // why: the text is inside its host
        var needed = text.TextLayout.Height;
        Assert.True(
            text.Bounds.Height >= needed - 0.5 && top >= host.BorderThickness.Top - 0.5 && top + needed <= host.Bounds.Height - host.BorderThickness.Bottom + 0.5,
            string.Create(CultureInfo.InvariantCulture, $"{label}: a {needed:F1} px line at {top:F1} does not fit {host.Bounds.Height:F1} px at scale 1.3"));
    }

    [Fact]
    public Task Work_segment_chips_and_repo_picker_fit_their_text_without_clipping_at_1000_px_and_text_scale_1_3() => OnUi(async () =>
    {
        var (window, shell) = await Connected(width: 1000, height: 800);
        shell.GoTo(PageId.Work);
        Settle(window);

        Scaled(1.3, () =>
        {
            Settle(window);
            AssertFitsHeight(Named<Button>(window, "SegmentAll"), "SegmentAll");
            AssertFitsHeight(Named<Button>(window, "SegmentRunning"), "SegmentRunning");
            AssertFitsHeight(Named<ComboBox>(window, "QueueRepo"), "QueueRepo");
        });
    });

    [Fact]
    public Task Home_queued_ages_are_not_clipped_at_1000_px_and_text_scale_1_3() => OnUi(async () =>
    {
        var item = new ItemSummaryView("ITM-01JN9", "A long queued item title that trims before the age clips", "acme/app", "new", Step: null, A.Noon.AddHours(-12).AddMinutes(-49), PrimaryAction: null, Actions: []);
        var view = new QueueView([new QueueGroupView("queued", [item], "Nothing is queued.")], "Nothing in the queue.", new AsOfView(1, 1, A.Noon, Rebuilding: false, Stalled: false));
        Server.QueueView = new RouteAnswer(HttpStatusCode.OK, JsonSerializer.Serialize(view, SindriApiClient.Json));
        var (window, _) = await Connected(width: 1000, height: 800);

        Scaled(1.3, () =>
        {
            Settle(window);
            var panel = Named<Border>(window, "QueuedPanel");
            var age = Named<ItemsControl>(window, "QueuedRows").GetVisualDescendants().OfType<TextBlock>()
                .First(t => t.IsEffectivelyVisible && string.Equals(t.Text, "12h 49m", StringComparison.Ordinal));
            Assert.DoesNotContain(age.TextLayout.TextLines, line => line.HasCollapsed);
            Assert.True(
                age.TextLayout.WidthIncludingTrailingWhitespace <= age.Bounds.Width + 0.5,
                string.Create(CultureInfo.InvariantCulture, $"queued age needs {age.TextLayout.WidthIncludingTrailingWhitespace:F1} px, got {age.Bounds.Width:F1} px"));
            Assert.True(Box(window, age).Right <= Box(window, panel).Right + 0.5, "queued age runs past the panel edge");
        });
    });

    [Fact]
    public Task Context_files_columns_keep_a_gap_without_overlap_at_1000_px_and_text_scale_1_3() => OnUi(async () =>
    {
        var (window, shell) = await Connected(width: 1000, height: 800);
        shell.GoTo(PageId.Context);
        Settle(window);
        await shell.Context.FileMap.Load("src/tabs/", Token);
        shell.Context.ChooseView(files: true);
        await Until(window, () => Visible(window, "FileRows"), "the file rows never drew: " + shell.Context.FileMap.Problem);

        Scaled(1.3, () =>
        {
            Settle(window);
            var status = window.GetVisualDescendants().OfType<TextBlock>()
                .First(t => t.IsEffectivelyVisible && string.Equals(t.Text, Labels.ContextPagesSuggested, StringComparison.Ordinal));
            var row = status.GetVisualAncestors().OfType<Border>().First(b => b.Classes.Contains("file-row"));
            var grid = Assert.IsType<Grid>(row.Child);
            var next = grid.Children.OfType<TextBlock>().First(t => Grid.GetColumn(t) == 1);
            var gap = Box(window, next).Left - Box(window, status).Right;
            Assert.True(gap >= 4, string.Create(CultureInfo.InvariantCulture, $"Context Files status and For column have {gap:F1} px gap"));
        });
    });

    [Fact]
    public Task Reviews_column_headers_keep_a_gap_and_fit_at_1000_px_and_text_scale_1_3() => OnUi(async () =>
    {
        var (window, shell) = await Connected(width: 1000, height: 800);
        shell.GoTo(PageId.Reviews);
        await Until(window, () => !shell.Reviews.IsLoading && Visible(window, "ReviewsRepos"));

        Scaled(1.3, () =>
        {
            Settle(window);
            var header = Named<Control>(window, "ReviewsRepos").GetVisualDescendants().OfType<Grid>()
                .First(g => g.Children.OfType<TextBlock>().Any(t => string.Equals(t.Text, Labels.ReviewsColPr, StringComparison.Ordinal)));
            TextBlock[] cols = [.. header.Children.OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).OrderBy(Grid.GetColumn)];
            Assert.Equal(6, cols.Length);
            foreach (var col in cols)
            {
                Assert.DoesNotContain(col.TextLayout.TextLines, line => line.HasCollapsed);
                Assert.True(
                    col.TextLayout.WidthIncludingTrailingWhitespace <= col.Bounds.Width + 0.5,
                    string.Create(CultureInfo.InvariantCulture, $"{col.Text} needs {col.TextLayout.WidthIncludingTrailingWhitespace:F1} px, got {col.Bounds.Width:F1} px"));
            }

            for (var i = 0; i < cols.Length - 1; i++)
            {
                var gap = Box(window, cols[i + 1]).Left - Box(window, cols[i]).Right;
                Assert.True(gap >= 4, string.Create(CultureInfo.InvariantCulture, $"{cols[i].Text} and {cols[i + 1].Text} have {gap:F1} px gap"));
            }

            AssertRowCellsStayInTheirColumns(window);
        });
    });

    // Every word of every PR row ends before the next column starts.
    private static void AssertRowCellsStayInTheirColumns(Window window)
    {
        var rows = window.GetVisualDescendants().OfType<Button>().Where(b => string.Equals(b.Name, "ReviewRowOpen", StringComparison.Ordinal) && b.IsEffectivelyVisible).ToList();
        Assert.NotEmpty(rows);
        foreach (var grid in rows.Select(row => row.GetVisualDescendants().OfType<Grid>().First(g => g.ColumnDefinitions.Count == 6)))
        {
            var left = Box(window, grid).Left;
            foreach (var cell in grid.Children)
            {
                var column = Grid.GetColumn(cell);
                var edge = left + grid.ColumnDefinitions.Take(column + 1).Sum(c => c.ActualWidth) + (column * grid.ColumnSpacing);
                foreach (var text in cell.GetSelfAndVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible))
                {
                    var end = Box(window, text).Left + text.TextLayout.WidthIncludingTrailingWhitespace;
                    Assert.True(end <= edge + 0.5, string.Create(CultureInfo.InvariantCulture, $"'{text.Text}' ends at {end:F1} px, its column at {edge:F1} px"));
                }
            }
        }
    }
}
