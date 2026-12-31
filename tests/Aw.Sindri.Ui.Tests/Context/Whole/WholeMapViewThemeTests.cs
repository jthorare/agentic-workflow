using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Context.Whole;
using Aw.Sindri.Ui.Views.Controls;
using MapView = Aw.Sindri.Ui.Views.Context.Whole.WholeMapView;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>#6112: the context map's mini-map cards hold their brush, so a theme switch while the map is open fills them again.</summary>
[Lane(TestLane.Integration)]
public sealed class WholeMapViewThemeTests
{
    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    // Brush.Area1 to Brush.Area6 as one look draws them.
    private static List<Color> Areas(Application app, ThemeVariant variant) =>
        [.. Enumerable.Range(1, 6).Select(i => app.TryGetResource(FormattableString.Invariant($"Brush.Area{i}"), variant, out var found) && found is ISolidColorBrush brush ? brush.Color : default)];

    private static Color FirstCard(Window window) =>
        ((ISolidColorBrush)window.GetVisualDescendants().OfType<MiniMapControl>().Single(m => string.Equals(m.Name, "WholeMiniMap", StringComparison.Ordinal)).Nodes[0].Fill).Color;

    [Fact]
    public async Task The_minimap_cards_take_the_light_area_colour_when_the_theme_switches()
    {
        var result = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(WholeMapViewThemeTests).Assembly).Dispatch(() =>
        {
            var app = Application.Current!; // why: the headless session starts the app
            var map = new WholeMapViewModel(() => TimeZoneInfo.Utc);
            map.Show(WholeMapLayoutTests.Draft("nodes-small"));
            var window = new Window { Content = new MapView { DataContext = map }, Width = 1280, Height = 900 };
            try
            {
                window.Show();
                Settle(window);
                var dark = Areas(app, ThemeVariant.Dark).IndexOf(FirstCard(window));
                app.RequestedThemeVariant = ThemeVariant.Light;
                Settle(window);
                return (Area: dark, Card: FirstCard(window), Light: Areas(app, ThemeVariant.Light));
            }
            finally
            {
                app.RequestedThemeVariant = ThemeVariant.Dark;
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }
        }, TestContext.Current.CancellationToken);

        Assert.InRange(result.Area, 0, 5);
        Assert.Equal(result.Light[result.Area], result.Card);
    }
}
