using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.ViewModels.Controls;
using Aw.Sindri.Ui.Views.Context.Sources;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Context;

/// <summary>The inspector's sources table (#4827): the header and the origin row start each column at the same x, and an empty When reads as a dash.</summary>
[Lane(TestLane.Integration)]
public sealed class SourcesPanelColumnsTests
{
    private const string Anchor = "feature:tabs.tab-manager";
    private const string Node = "code:src/tabs/TabManager.ts";
    private const double Tolerance = 0.5;
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task<SourcesPanelViewModel> OriginOnly()
    {
        var clipboard = new FakeClipboard();
        var clock = new FakeTimeProvider(A.Noon);
        var catalog = new CatalogViewModel(clipboard, clock);
        var page = new ContextPageViewModel(new ContextPorts(new FakeSindriApi(), () => new Uri("http://127.0.0.1:1/"), clipboard, clock, catalog, _ => { })) { AnchorText = Anchor };
        await page.Submit(Token);
        Assert.NotNull(page.Map);

        // No API for the panel: it shows only the origin row, the one with no synced source.
        var panel = new SourcesPanelViewModel(new ContextPorts(new FakeSindriApi(), () => null, clipboard, clock, catalog, _ => { }));
        await panel.Show(page.Map, Node, Token);
        return panel;
    }

    private static double X(Visual visual, Window window) => visual.TranslatePoint(default, window)!.Value.X;

    private static string Differ(string column, double header, double row) =>
        string.Create(CultureInfo.InvariantCulture, $"the {column} column starts at x={header} in the header and x={row} in the origin row");

    [Fact]
    public async Task The_origin_row_starts_each_column_where_the_header_does()
    {
        var panel = await OriginOnly();
        var row = Assert.Single(panel.Rows);

        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SourcesPanelColumnsTests).Assembly).Dispatch(() =>
        {
            var view = new SourcesPanel { DataContext = panel };
            var window = new Window { Content = view, Width = 1280, Height = 700 };
            window.Show();
            try
            {
                Settle(window);
                var texts = view.GetVisualDescendants().OfType<TextBlock>().ToList();
                var rows = view.FindControl<ItemsControl>("SourceRows")!;
                var rowTexts = rows.GetVisualDescendants().OfType<TextBlock>().ToList();

                var headerSure = texts.First(t => t.Text == panel.SureColumn);
                var rowSure = rowTexts.First(t => t.Text == row.Sure);
                var headerWhen = texts.First(t => t.Text == panel.WhenColumn);
                var rowWhen = rowTexts.First(t => Grid.GetColumn(t) == 1);

                Assert.True(Math.Abs(X(headerSure, window) - X(rowSure, window)) <= Tolerance, Differ("How sure", X(headerSure, window), X(rowSure, window)));
                Assert.True(Math.Abs(X(headerWhen, window) - X(rowWhen, window)) <= Tolerance, Differ("When", X(headerWhen, window), X(rowWhen, window)));
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);
    }

    [Fact]
    public async Task An_origin_row_has_no_time_so_its_When_reads_as_a_dash()
    {
        var panel = await OriginOnly();
        var row = Assert.Single(panel.Rows);

        Assert.Equal(Labels.EmptyCell, row.When);
    }
}
