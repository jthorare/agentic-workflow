using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Views.Workshop;

namespace Aw.Sindri.Ui.Tests.Workshop;

public sealed partial class MarkLayerViewTests
{
    [Fact]
    public Task A_managed_page_keeps_marking_and_the_preview_in_the_owner_window() => OnPage((window, marking) =>
    {
        // Exercise the same WebSurface as the system page with an in-window renderer, even on macOS.
        var surface = window.GetVisualDescendants().OfType<WebSurface>().Single();
        var button = Assert.IsType<Button>(surface.Child);
        surface.Page = new FakeWebPage(static _ => false);
        surface.Child = button;
        var at = new Point(100, 200);
        Start(window, marking);
        window.MouseMove(at);
        Settle(window);

        var outline = Find<Border>(window, "MarkOutline");
        Assert.Same(window, TopLevel.GetTopLevel(outline));
        Assert.True(outline.IsEffectivelyVisible);
        Assert.Empty(window.OwnedWindows);
        Click(window, at);
        Assert.True(marking.HasPart);
        Assert.Equal(marking.Outline, Assert.Single(_page.Framed));
        Press(window, "FaultLarge");
        Assert.True(Find<Image>(window, "MarkPicture").IsEffectivelyVisible);
        Assert.Empty(window.OwnedWindows);
        Click(window, at);
        Assert.False(marking.ShowsLarge);
        Assert.Equal(0, _pressed);

        Key(window, PhysicalKey.Escape);
        Assert.False(marking.IsMarking);
        Click(window, at);
        Assert.Equal(1, _pressed);
    }, systemPage: true);
}
