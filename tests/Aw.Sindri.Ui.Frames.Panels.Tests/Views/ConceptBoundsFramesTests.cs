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
public sealed class ConceptBoundsFramesTests : FrameHost
{
    [Theory]
    [InlineData(1000)]
    [InlineData(1728)]
    public Task Every_file_count_stays_put_and_all_labels_and_controls_fit_as_the_pin_slot_appears(int width) => OnUi(async () =>
    {
        Server.ContextPinsAnswer = _ => AConcepts.Served(AConcepts.Pinned());
        var concepts = AConcepts.Ok(
        [
            AConcepts.Concept("concept:billing", "Billing", code: 125, source: "override"),
            AConcepts.Concept("concept:refunds", "Refunds", features: 0, source: "override"),
            AConcepts.Concept("concept:auth", "Sign in and recover access to a shared workspace after changing devices", code: 1, source: "override"),
            AConcepts.Concept("concept:alerts", "Alerts", code: 17),
        ]);
        Server.ContextConceptsAnswer = _ => AConcepts.Served(concepts with { PagesInNoConcept = 8 });
        var (window, shell) = await Connected(width: width, height: 900);
        window.RequestedThemeVariant = ThemeVariant.Dark;
        shell.GoTo(PageId.Context);
        await Until(window, () => shell.Context.ShowConcepts && shell.Context.Concepts.ShowNewPin);
        shell.Context.Concepts.SetNewSuggested("concept:billing", 24);
        shell.Context.Concepts.SetNewSuggested("concept:auth", 1);
        Settle(window);

        var host = Named<Grid>(window, "ConceptsHost");
        var fileX = CheckLayout(window, host);
        FocusAndCheck(window, host, fileX, "billing", "ConceptEditPin.", initiallyVisible: false);
        FocusAndCheck(window, host, fileX, "refunds", "ConceptEditPin.", initiallyVisible: true);
        FocusAndCheck(window, host, fileX, "auth", "ConceptEditPin.", initiallyVisible: false);
        FocusAndCheck(window, host, fileX, "alerts", "ConceptPin.", initiallyVisible: false);

        var refunds = host.GetVisualDescendants().OfType<Button>().Single(b => AutomationProperties.GetAutomationId(b) == "ConceptOpen.concept:refunds");
        Assert.True(refunds.Focus(NavigationMethod.Tab));
        Settle(window);
        CheckFocusedRefunds(window, host, refunds, width);
        var otherWidth = width == 1000 ? 1728 : 1000;
        window.Width = otherWidth;
        Settle(window);
        CheckFocusedRefunds(window, host, refunds, otherWidth);
    });

    private static void CheckFocusedRefunds(Window window, Grid host, Button refunds, int width)
    {
        Assert.Equal(width, window.Bounds.Width);
        Assert.True(refunds.IsFocused);
        var row = refunds.GetVisualAncestors().OfType<Border>().Single(b => AutomationProperties.GetAutomationId(b) == "PinCard.refunds");
        var note = row.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == Labels.PinMatchesNothing);
        var edit = row.GetVisualDescendants().OfType<Button>().Single(b => AutomationProperties.GetAutomationId(b) == "ConceptEditPin.concept:refunds");
        Assert.True(note.IsEffectivelyVisible);
        Assert.True(edit.IsEffectivelyVisible);
        Assert.True(Box(window, row).Contains(Box(window, note)));
        Assert.True(Box(window, row).Contains(Box(window, edit)));
        Assert.False(Box(window, note).Intersects(Box(window, edit)));
        _ = CheckLayout(window, host);
    }

    private static void FocusAndCheck(Window window, Grid host, double fileX, string id, string action, bool initiallyVisible)
    {
        Button Find(string prefix) => host.GetVisualDescendants().OfType<Button>().Single(b => AutomationProperties.GetAutomationId(b) == prefix + "concept:" + id);
        var pin = Find(action);
        Assert.Equal(initiallyVisible, pin.IsEffectivelyVisible);
        Assert.True(Find("ConceptOpen.").Focus(NavigationMethod.Tab));
        Settle(window);
        Assert.True(pin.IsEffectivelyVisible);
        Assert.Equal(fileX, CheckLayout(window, host));
    }

    // why: every measured control belongs to this window's visual tree.
    private static Rect Box(Window window, Visual control) => new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);

    private static double CheckLayout(Window window, Grid host)
    {
        var buttons = host.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).ToList();
        Assert.Contains(Named<Button>(host, "NewPinButton"), buttons);
        Assert.Contains(Named<Button>(host, "AddSeveralButton"), buttons);
        Assert.Contains(Named<Button>(host, "ContextNoConceptLink"), buttons);
        var labels = host.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text)).ToList();
        CheckBounds(window, host, buttons);
        CheckBounds(window, host, labels);
        foreach (var label in labels)
        {
            Assert.DoesNotContain(label.TextLayout.TextLines, line => line.HasCollapsed);
            Assert.True(label.TextLayout.Width <= label.Bounds.Width + 0.5, label.Text);
            Assert.True(label.TextLayout.Height <= label.Bounds.Height + 0.5, label.Text);
            foreach (var button in buttons)
            {
                var text = Box(window, label);
                var bounds = Box(window, button);
                Assert.True(button.IsVisualAncestorOf(label) ? bounds.Contains(text) : !bounds.Intersects(text), label.Text);
            }
        }

        double FileX(string text) => Box(window, labels.Single(t => t.Text == text)).Left;
        var x = FileX("125 files");
        Assert.Equal(x, FileX("no files yet"));
        Assert.Equal(x, FileX("1 file"));
        Assert.Equal(x, FileX("17 files"));
        return x;
    }

    private static void CheckBounds<T>(Window window, Grid host, List<T> controls)
        where T : Control
    {
        foreach (var control in controls)
        {
            var box = Box(window, control);
            Assert.True(box.Width > 0 && box.Height > 0);
            Assert.True(Box(window, host).Contains(box));
            Assert.True(new Rect(window.Bounds.Size).Contains(box));
            Assert.True(box.Width >= control.DesiredSize.Width - control.Margin.Left - control.Margin.Right - 0.5);
            Assert.True(box.Height >= control.DesiredSize.Height - control.Margin.Top - control.Margin.Bottom - 0.5);
            Assert.DoesNotContain(controls, other => other != control && box.Intersects(Box(window, other)));
        }
    }
}
