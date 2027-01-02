using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Resources;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Resources;
using Aw.Sindri.Ui.Views.Resources;

namespace Aw.Sindri.Ui.Tests.Resources;

/// <summary>The keyboard ring of a shared button in a row is the app's one ring, round the button (UI spec §11.1: 2 px, 4 px out).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class ResourcesFocusRingTests : FrameHost
{
    private readonly FakeSindriApi _server = new();

    [Fact]
    public Task The_ring_of_Purge_goes_round_the_button() => OnUi(async () =>
    {
        _server.SeedResources(new ResourceView("workflow:triage", "database", "triage.db", 1024, "/state/triage.db"));
        var page = new ResourcesPageViewModel(_server);
        await page.Refresh(new Uri("http://127.0.0.1:7410/"), Token);
        var window = new Window { Width = 1200, Height = 900, Content = new ScrollViewer { Content = new ResourcesPage { DataContext = page } } };
        window.Show();
        try
        {
            Settle(window);
            var button = Named<Button>(window, "ResourcePurge");

            Assert.True(button.Focus(NavigationMethod.Tab));
            Settle(window);

            var layer = AdornerLayer.GetAdornerLayer(button)!;
            var ring = Assert.Single(layer.Children, c => ReferenceEquals(AdornerLayer.GetAdornedElement(c), button));
            // why: the layer places a ring by its transform, so the ring's bounds count from the button's own corner
            Assert.Equal(new Rect(button.Bounds.Size).Inflate(4), ring.Bounds);
        }
        finally
        {
            window.Close();
        }
    });
}
