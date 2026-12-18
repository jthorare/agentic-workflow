using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Context.Concepts;
using Aw.Sindri.Ui.Views.Context.Concepts;

namespace Aw.Sindri.Ui.Tests.Context.Concepts;

[Lane(TestLane.Integration)]
public sealed class ConceptSourceVisibilityTests
{
    [Fact]
    public async Task Pinned_and_suggested_sources_stay_in_the_tooltip_and_accessibility_help_even_on_focus()
    {
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ConceptSourceVisibilityTests).Assembly).Dispatch(() =>
        {
            var layer = new ConceptLayerViewModel(_ => { });
            layer.WirePins(_ => { }, () => "aw-split-panes", TimeZoneInfo.Utc);
            layer.Show(AConcepts.Ok(
            [
                AConcepts.Concept("concept:billing", "Billing", code: 125, source: "override"),
                AConcepts.Concept("concept:refunds", "Refunds", code: 2, source: "override"),
                AConcepts.Concept("concept:auth", "Auth", code: 1, source: "override"),
                AConcepts.Concept("concept:reports", "Reports", code: 7),
                AConcepts.Concept("concept:alerts", "Alerts", code: 17),
            ]));
            layer.ShowPins(AConcepts.Pinned());
            var view = new ConceptLayerView { DataContext = layer };
            var window = new Window { Content = view, Width = 1000, Height = 700 };
            try
            {
                window.Show();
                CheckSources(window, view);
                foreach (var row in OpenButtons(view))
                {
                    Assert.True(row.Focus(NavigationMethod.Tab));
                    CheckSources(window, view);
                    Assert.True(row.IsFocused);
                }
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, TestContext.Current.CancellationToken);
    }

    private static Button[] OpenButtons(ConceptLayerView view) => [.. view.GetVisualDescendants().OfType<Button>()
        .Where(b => AutomationProperties.GetAutomationId(b)?.StartsWith("ConceptOpen.", StringComparison.Ordinal) == true)];

    private static void CheckSources(Window window, ConceptLayerView view)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        var visible = view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
        Assert.DoesNotContain("Set by a person", visible, StringComparer.Ordinal);
        Assert.DoesNotContain("Suggested", visible, StringComparer.Ordinal);
        var rows = OpenButtons(view);
        CheckRow(rows, "billing", "Set by a person");
        CheckRow(rows, "refunds", "Set by a person");
        CheckRow(rows, "auth", "Set by a person");
        CheckRow(rows, "reports", "Suggested");
        CheckRow(rows, "alerts", "Suggested");
    }

    private static void CheckRow(Button[] rows, string id, string source)
    {
        var row = Assert.Single(rows, b => AutomationProperties.GetAutomationId(b) == "ConceptOpen.concept:" + id);
        Assert.True(row.IsEffectivelyVisible);
        Assert.Equal(source, AutomationProperties.GetHelpText(row), StringComparer.Ordinal);
        Assert.Contains(source, Assert.IsType<string>(ToolTip.GetTip(row)).Split(Environment.NewLine), StringComparer.Ordinal);
    }
}
