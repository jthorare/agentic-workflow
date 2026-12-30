using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A long press on a link of a chat offers Copy and opens nothing; a tap is what opens.</summary>
public sealed partial class SelectionBubbleTests
{
    [Theory]
    [InlineData(381, 678)]
    [InlineData(866, 669)]
    public Task A_long_press_on_a_link_offers_Copy_and_a_tap_still_opens(double width, double height) => WallScreen.OnUi(1, async () =>
    {
        var (window, _) = Open("9v-mate-link-on-computer", width, height);
        var link = window.GetVisualDescendants().OfType<Button>().Single(static b => b.IsEffectivelyVisible && b.DataContext is CardLink { Address.IsFile: true });
        link.BringIntoView();
        Fingers.Draw(window);

        Hold(window, Fingers.Middle(window, link));

        Assert.DoesNotContain(window.GetVisualDescendants().OfType<TextBlock>(), static t => t.IsEffectivelyVisible && t.Text?.EndsWith("build.log", StringComparison.Ordinal) == true && t.Text.StartsWith("This only", StringComparison.Ordinal));
        Press(window, "Copy");
        Assert.Equal("file:///Users/dev/shop/build.log", await window.Clipboard!.TryGetTextAsync());

        Touch(window, Fingers.Middle(window, link));

        _ = Assert.Single(window.GetVisualDescendants().OfType<TextBlock>(), static t => t.IsEffectivelyVisible && string.Equals(t.Text, "This only opens on the computer, not on this phone. file:///Users/dev/shop/build.log", StringComparison.Ordinal));
        window.Close();
    });

    private static void Press(Window window, string header)
    {
        var item = window.GetVisualDescendants().OfType<MenuItem>().Single(m => m.IsEffectivelyVisible && Equals(m.Header, header));
        Touch(window, Fingers.Middle(window, item));
        Fingers.Draw(window);
    }

    private static void Hold(Window window, Point spot)
    {
        var held = false;
        void Held(object? sender, HoldingRoutedEventArgs e) => held |= e.HoldingState == HoldingState.Started;
        window.AddHandler(InputElement.HoldingEvent, Held, handledEventsToo: true);
        var finger = window.TouchBegin(spot);

        // why: Avalonia times a long press with a dispatcher timer of its own, on the real clock: there is no clock to hand it
        for (var turn = 0; !held && turn < 500; turn++)
        {
            RealTime.Sleep(TimeSpan.FromMilliseconds(10));
            Dispatcher.UIThread.Post(static () => { });
            Dispatcher.UIThread.RunJobs();
        }

        Assert.True(held, "no long press in 5 s");
        window.TouchEnd(finger, spot);
        window.RemoveHandler(InputElement.HoldingEvent, Held);
        Fingers.Draw(window);
    }
}
