using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Frames.Panels.Tests.Views;

[Lane(TestLane.Integration)]
public sealed class ConceptColumnsFramesTests : FrameHost
{
    private const string LongName = "Sign in and recover access to a shared workspace after changing devices";

    [Theory]
    [InlineData(1728)]
    [InlineData(1000)]
    public Task Mixed_suggestions_and_keyboard_focus_keep_the_map_columns_aligned(int width) => OnUi(async () =>
    {
        Server.ContextPinsAnswer = _ => AConcepts.Served(AConcepts.Pinned());
        var concepts = AConcepts.Ok(
        [
            AConcepts.Concept("concept:billing", "Billing", code: 125, source: "override"),
            AConcepts.Concept("concept:refunds", "Refunds", features: 0, source: "override"),
            AConcepts.Concept("concept:auth", LongName, code: 1, source: "override"),
            AConcepts.Concept("concept:alerts", "Alerts", code: 17),
        ]);
        Server.ContextConceptsAnswer = _ => AConcepts.Served(concepts with { PagesInNoConcept = 8 });
        var (window, shell) = await Connected(width: width, height: 900);
        window.RequestedThemeVariant = ThemeVariant.Dark;
        shell.GoTo(PageId.Context);
        var layer = shell.Context.Concepts;
        await Until(window, () => shell.Context.ShowConcepts && layer.ShowNewPin);
        layer.SetNewSuggested("concept:billing", 24);
        layer.SetNewSuggested("concept:auth", 1);
        Frame(window, string.Create(CultureInfo.InvariantCulture, $"concept-columns-{width}"), "context-");

        var list = Named<ItemsControl>(window, "ConceptList");
        var before = Columns(window, list);
        var open = ButtonFor(list, "ConceptOpen.concept:auth");
        Assert.True(open.Focus(NavigationMethod.Tab));
        Settle(window);
        Assert.Equal(before, Columns(window, list));
        Assert.Contains("Set by a person", string.Concat(ToolTip.GetTip(open) as string, " ", AutomationProperties.GetName(open)), StringComparison.Ordinal);
        Assert.InRange(list.GetVisualDescendants().OfType<TextBlock>().Count(t => t.IsEffectivelyVisible && t.Text == "Set by a person"), 0, 1);
        CheckEmptyPin(window, list);
    });

    private static Button ButtonFor(ItemsControl list, string id) =>
        list.GetVisualDescendants().OfType<Button>().First(b => AutomationProperties.GetAutomationId(b) == id);

    // why: every measured control belongs to this window's visual tree.
    private static Rect Box(Window window, Visual control) => new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);

    private static (double Name, double Suggestions, double Files) Columns(Window window, ItemsControl list)
    {
        var rows = list.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).ToList();
        Rect Cell(string text) => Box(window, rows.First(t => t.Text == text));

        var name = Cell("Billing");
        var suggestions = Cell("24 new suggested pages");
        var files = Cell("125 files");
        Assert.Equal(name.Left, Cell(LongName).Left);
        Assert.Equal(name.Left, Cell("Refunds").Left);
        Assert.Equal(suggestions.Left, Cell("1 new suggested page").Left);
        Assert.Equal(files.Left, Cell("1 file").Left);
        Assert.Equal(files.Left, Cell("no files yet").Left);
        Assert.Equal(files.Left, Cell("17 files").Left);
        Assert.True(Cell(LongName).Width > 0 && Cell(LongName).Right <= suggestions.Left);
        Assert.True(suggestions.Width > 0 && suggestions.Right <= files.Left && files.Right <= window.Bounds.Width);
        var link = Named<Button>(window, "ContextNoConceptLink");
        Assert.True(link.IsEffectivelyVisible);
        Assert.InRange(Math.Abs(Box(window, link).Center.X - suggestions.Center.X), 0, 180);
        return (name.Left, suggestions.Left, files.Left);
    }

    private static void CheckEmptyPin(Window window, ItemsControl list)
    {
        var edit = ButtonFor(list, "ConceptEditPin.concept:refunds");
        Assert.True(edit.IsEffectivelyVisible && edit.Bounds.Width > 0);
        var row = list.GetVisualDescendants().OfType<Border>().First(b => AutomationProperties.GetAutomationId(b) == "PinCard.refunds");
        var note = row.GetVisualDescendants().OfType<TextBlock>().First(t => t.IsEffectivelyVisible && t.Text == Labels.PinMatchesNothing);
        Assert.True(Box(window, row).Contains(Box(window, note)));
        Assert.True(Box(window, row).Contains(Box(window, edit)));
        Assert.False(Box(window, edit).Intersects(Box(window, note)));
    }
}
