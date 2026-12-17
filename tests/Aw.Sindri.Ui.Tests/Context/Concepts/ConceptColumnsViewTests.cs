using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Context.Concepts;
using Aw.Sindri.Ui.Views.Context.Concepts;

namespace Aw.Sindri.Ui.Tests.Context.Concepts;

/// <summary>
/// The concept list as drawn (#5229): names, new suggested pages, files and the last change each keep one column on every row and under their head,
/// at the widest and the narrowest window, with zero, one and twenty-four suggested pages and a name too long for its column.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class ConceptColumnsViewTests
{
    private const string LongName = "Shift swap approvals for agency staff across every site, ward and on-call rota in the region, with the exceptions the night coordinators agreed for bank holidays, school breaks and the winter surge plan, plus the notice periods each union agreed for swaps that cross a pay period boundary";

    private static readonly MapRebuildView _idle = new(MapRebuildPhases.Idle, Progress: null, RetryAt: null, Stale: false, Failed: null);

    private static readonly string[] _columns = ["concept-new-pages", "concept-files", "concept-changed"];

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static PinView Pin(string id, string name) => new(id, name, "def of " + name, [], [], FolderRules: 0, "profile", "approved", Change: null);

    // Two pinned concepts (one with nothing in the map, so it carries the problem line), then three suggested ones: no new page, 24 new pages, and the long name.
    private static (Window Window, ConceptLayerView View, ConceptLayerViewModel Layer) Show(double width)
    {
        var layer = new ConceptLayerViewModel(_ => { });
        layer.WirePins(_ => { }, () => "api", TimeZoneInfo.Utc);
        layer.Show(
            AConcepts.Ok(
            [
                AConcepts.Concept("concept:auth", "Auth", "Who may sign in.", code: 40) with { LastChanged = new DateTimeOffset(2026, 11, 13, 9, 0, 0, TimeSpan.Zero) },
                AConcepts.Concept("concept:notify", "Notify", code: 1234),
                AConcepts.Concept("concept:swaps", LongName, code: 3),
                AConcepts.Concept("concept:billing", "Billing", code: 12, source: "override"),
                AConcepts.Concept("concept:refunds", "Refunds", features: 0, code: 0, source: "override"),
            ]),
            new Dictionary<string, int>(StringComparer.Ordinal) { ["concept:billing"] = 1, ["concept:notify"] = 24 });
        layer.ShowPins(new PinsView(1, "api", "file-h", "v1", [Pin("billing", "Billing"), Pin("refunds", "Refunds")], _idle));
        var view = new ConceptLayerView { DataContext = layer };
        var window = new Window { Content = view, Width = width, Height = 700 };
        window.Show();
        Settle(window);
        return (window, view, layer);
    }

    private static (double Left, double Right) Span(Control control, Window window)
    {
        var at = control.TranslatePoint(default, window) ?? default;
        return (Math.Round(at.X), Math.Round(at.X + control.Bounds.Width));
    }

    private static List<TextBlock> Cells(ConceptLayerView view, string column) =>
        [.. view.FindControl<ItemsControl>("ConceptList")!.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains(column))];

    private static Border Row(ConceptLayerView view, string name) =>
        view.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("concept-row") && b.DataContext is ConceptTileViewModel tile && string.Equals(tile.Name, name, StringComparison.Ordinal));

    [Theory]
    [InlineData(1728)]
    [InlineData(1000)]
    public async Task Each_column_keeps_one_position_on_every_row_and_under_its_head(double width)
    {
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ConceptColumnsViewTests).Assembly).Dispatch(() =>
        {
            var (window, view, _) = Show(width);
            try
            {
                string[] heads = ["ColumnNewPages", "ColumnFiles", "ColumnChanged"];
                for (var i = 0; i < _columns.Length; i++)
                {
                    var cells = Cells(view, _columns[i]);
                    var spans = cells.Select(c => Span(c, window)).Distinct().ToList();
                    var head = Span(view.FindControl<TextBlock>(heads[i])!, window);

                    Assert.Equal(5, cells.Count);
                    var span = Assert.Single(spans);
                    Assert.InRange(span.Left - head.Left, -1, 1);
                    Assert.InRange(span.Right - head.Right, -1, 1);
                    Assert.True(span.Right <= width, _columns[i] + " runs past the window");
                }

                Assert.Equal(["1", string.Empty, string.Empty, "24", string.Empty], [.. Cells(view, "concept-new-pages").Select(c => c.Text ?? string.Empty)]);
                Assert.Equal(["12", "0", "40", "1234", "3"], [.. Cells(view, "concept-files").Select(c => c.Text ?? string.Empty)]);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(1728)]
    [InlineData(1000)]
    public async Task A_long_name_is_cut_before_the_counts_and_every_name_starts_at_one_edge(double width)
    {
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ConceptColumnsViewTests).Assembly).Dispatch(() =>
        {
            var (window, view, _) = Show(width);
            try
            {
                var names = Cells(view, "concept-name");
                var counts = Span(Cells(view, "concept-new-pages")[0], window);
                var longName = names.Single(n => string.Equals(n.Text, LongName, StringComparison.Ordinal));

                _ = Assert.Single(names.Select(n => Span(n, window).Left).Distinct());
                Assert.All(names, n => Assert.True(Span(n, window).Right <= counts.Left, "a name runs under the counts"));
                Assert.True(longName.TextLayout.TextLines[0].HasCollapsed, "the long name is not cut with an ellipsis");
                Assert.StartsWith(LongName, ((ConceptTileViewModel)longName.DataContext!).Tip, StringComparison.Ordinal);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task The_pin_button_shows_under_the_pointer_without_moving_the_columns()
    {
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ConceptColumnsViewTests).Assembly).Dispatch(() =>
        {
            var (window, view, _) = Show(1000);
            try
            {
                var row = Row(view, "Auth");
                var files = row.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("concept-files"));
                var before = Span(files, window);

                window.MouseMove(row.TranslatePoint(new Point(40, 10), window) ?? default, RawInputModifiers.None);
                Settle(window);

                var pin = row.GetVisualDescendants().OfType<Button>().Single(b => string.Equals(AutomationProperties.GetAutomationId(b), "ConceptPin.concept:auth", StringComparison.Ordinal));
                Assert.True(pin.IsEffectivelyVisible);
                Assert.Equal(before, Span(files, window));
                Assert.True(Span(pin, window).Left >= Span(Cells(view, "concept-changed")[0], window).Right, "the pin button covers the Changed column");
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task The_no_files_line_and_Edit_pin_are_inside_their_concepts_own_row()
    {
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ConceptColumnsViewTests).Assembly).Dispatch(() =>
        {
            var (window, view, _) = Show(1000);
            try
            {
                var row = Row(view, "Refunds");

                Assert.Contains(row.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && string.Equals(t.Text, Labels.PinMatchesNothing, StringComparison.Ordinal));
                Assert.Contains(row.GetVisualDescendants().OfType<Button>(), b => string.Equals(AutomationProperties.GetAutomationId(b), "ConceptEditPin.concept:refunds", StringComparison.Ordinal));
                Assert.DoesNotContain(Row(view, "Billing").GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && string.Equals(t.Text, Labels.PinMatchesNothing, StringComparison.Ordinal));
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Who_set_the_concepts_is_drawn_once_per_group_and_not_on_each_row()
    {
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ConceptColumnsViewTests).Assembly).Dispatch(() =>
        {
            var (window, view, _) = Show(1000);
            try
            {
                var drawn = view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).ToList();

                Assert.Equal(["Set by a person", "Suggested"], [.. drawn.Where(t => t.Classes.Contains("group-head")).Select(t => t.Text ?? string.Empty)]);
                _ = Assert.Single(drawn, t => string.Equals(t.Text, Labels.ContextConceptSetByPerson, StringComparison.Ordinal));
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Pages_in_no_concept_ends_at_the_suggested_pages_column_and_asks_for_its_panel_when_pressed()
    {
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ConceptColumnsViewTests).Assembly).Dispatch(() =>
        {
            var (window, view, layer) = Show(1000);
            try
            {
                var link = view.FindControl<Button>("NoConceptLink")!;
                var shownAtFirst = link.IsEffectivelyVisible;
                var asked = 0;
                view.NoConceptRequested += (_, _) => asked++;

                layer.SetPagesInNoConcept(12);
                Settle(window);
                link.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

                Assert.False(shownAtFirst);
                Assert.True(link.IsEffectivelyVisible);
                Assert.Equal("Pages in no concept (12)", AutomationProperties.GetName(link));
                Assert.InRange(Span(link, window).Right - Span(Cells(view, "concept-new-pages")[0], window).Right, -1, 1);
                Assert.Equal(1, asked);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, TestContext.Current.CancellationToken);
    }
}
