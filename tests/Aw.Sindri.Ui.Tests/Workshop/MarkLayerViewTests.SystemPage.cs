using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Views.Workshop;

namespace Aw.Sindri.Ui.Tests.Workshop;

public sealed partial class MarkLayerViewTests
{
    [Fact]
    public Task Marking_a_system_page_takes_the_pointer_above_the_native_view_until_Esc() => OnPage((window, marking) =>
    {
        var layer = window.GetVisualDescendants().OfType<MarkLayer>().Single();
        var outline = layer.GetControl<Border>("MarkOutline");
        var at = new Point(100, 200);
        Start(window, marking);

        var input = MarkSurface(window, layer, outline);
        input.MouseMove(at);
        Settle(input);
        Assert.True(outline.IsEffectivelyVisible);
        Assert.Equal(at, new Point(Canvas.GetLeft(outline), Canvas.GetTop(outline)));
        Click(input, at);
        Settle(window);
        Assert.Equal(0, _pressed);
        Assert.Equal("(0.250000, 0.500000)", _page.Asked[^1]);
        Assert.Equal(marking.Outline, Assert.Single(_page.Framed));
        Assert.True(Find<TextBox>(window, "FaultSentence").IsFocused);
        Assert.NotNull(Find<Image>(window, "FaultPicture").Source);

        Key(window, PhysicalKey.Escape);
        Assert.False(marking.IsMarking);
        Assert.False(outline.IsEffectivelyVisible);
        Click(window, at);
        Assert.Equal(1, _pressed);

        Start(window, marking);
        _ = MarkSurface(window, layer, outline);
        window.Content = null;
        Settle(window);
        Assert.Null(TopLevel.GetTopLevel(outline));
    }, systemPage: true);

    private static TopLevel MarkSurface(Window window, MarkLayer layer, Border outline)
    {
        // WKWebView draws above every sibling on the window's surface. GTK draws offscreen.
        var input = TopLevel.GetTopLevel(outline);
        Assert.NotNull(input);
        if (OperatingSystem.IsMacOS())
        {
            Assert.NotSame(window, input);
            Assert.Equal(layer.Bounds.Size, input.ClientSize);
        }
        else
        {
            Assert.Same(window, input);
        }

        return input;
    }
}
