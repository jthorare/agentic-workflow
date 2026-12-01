using System.Globalization;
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

/// <summary>The concept list holds a large repo (#2976): 500 concepts realize a screenful of row containers, and the arrow keys still move between rows.</summary>
[Lane(TestLane.Integration)]
public sealed class ConceptListVirtualizedTests
{
    private const int Tiles = 500;
    private const int MaxRealized = 40;

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static (Window Window, ConceptLayerView View) Show()
    {
        var layer = new ConceptLayerViewModel(_ => { });
        layer.Show(AConcepts.Ok([.. Enumerable.Range(0, Tiles).Select(i => AConcepts.Concept(
            string.Create(CultureInfo.InvariantCulture, $"concept:c{i}"), string.Create(CultureInfo.InvariantCulture, $"Concept {i}"), features: 1, code: Tiles - i))]));
        var view = new ConceptLayerView { DataContext = layer };
        var window = new Window { Content = view, Width = 1280, Height = 700 };
        window.Show();
        Settle(window);
        return (window, view);
    }

    [Fact]
    public async Task Five_hundred_concepts_realize_a_screenful_of_rows()
    {
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ConceptListVirtualizedTests).Assembly).Dispatch(() =>
        {
            var (window, view) = Show();
            try
            {
                var list = view.FindControl<ItemsControl>("ConceptList")!;
                var realized = list.ItemsPanelRoot!.Children.Count;
                Assert.InRange(realized, 1, MaxRealized);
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
    public async Task Down_still_moves_between_rows_of_a_long_list()
    {
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ConceptListVirtualizedTests).Assembly).Dispatch(() =>
        {
            var (window, view) = Show();
            try
            {
                var rows = view.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("result-open")).ToList();
                _ = rows[0].Focus(NavigationMethod.Tab);
                for (var i = 0; i < 3; i++)
                {
                    window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, keySymbol: null);
                    Settle(window);
                }

                Assert.Same(rows[3], window.FocusManager?.GetFocusedElement());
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
