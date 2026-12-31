using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Views.Workflows;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>#6112: the mini-map's cards hold their brush, so a theme switch while the canvas is open fills them again.</summary>
[Lane(TestLane.Integration)]
public sealed class GraphStageThemeTests
{
    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public async Task The_minimap_cards_take_the_light_ink_when_the_theme_switches()
    {
        var graph = await ChainGraph.Of(40);

        var result = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GraphStageThemeTests).Assembly).Dispatch(() =>
        {
            var app = Application.Current!; // why: the headless session starts the app
            var stage = new GraphStage { Graph = graph };
            var window = new Window { Content = stage, Width = 1440, Height = 784 };
            window.Show();
            Settle(window);
            try
            {
                for (var i = 0; i < 8; i++)
                {
                    stage.Canvas.ZoomIn();   // over twice the canvas, so the map shows
                }

                Settle(window);
                app.RequestedThemeVariant = ThemeVariant.Light;
                Settle(window);
                _ = app.TryGetResource("Brush.InkSubtle", ThemeVariant.Light, out var ink);
                return (Card: ((ISolidColorBrush)stage.Map.Nodes[0].Fill).Color, Ink: ((ISolidColorBrush)ink!).Color); // why: the token exists in both looks
            }
            finally
            {
                app.RequestedThemeVariant = ThemeVariant.Dark;
                window.Close();
            }
        }, TestContext.Current.CancellationToken);

        Assert.Equal(result.Ink, result.Card);
    }
}
