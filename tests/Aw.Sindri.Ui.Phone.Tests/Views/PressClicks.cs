using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Aw.Sindri.Ui.Phone.Tests.Support;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A press of a finger on a button: the button must stay where it was and about as large while the finger is down, and the release must click it.</summary>
internal static class PressClicks
{
    public static void Assert(Window window, Button button, Point spot)
    {
        var clicked = false;
        button.AddHandler(Button.ClickEvent, (_, _) => clicked = true);
        // why: without its transition the pressed picture is there at once, so this always reads the pressed button, never one part way (#6787)
        button.Transitions = null;
        var before = Middle(window, button);

        Fingers.Draw(window);
        window.MouseDown(spot, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        // why: a pressed button draws itself a little smaller about its middle, its corners move (2.8 points on a
        // button 280 wide, more the wider it is), its middle does not
        var held = Middle(window, button);
        Xunit.Assert.True(button.IsPressed, "the button is not pressed: the finger didn't reach it");
        Xunit.Assert.True(Math.Abs(held.Y - before.Y) <= 1 && Math.Abs(held.X - before.X) <= 1, $"the button's middle was at {before}, and under the finger it is at {held}");

        var (width, height) = Drawn(window, button);
        Xunit.Assert.True(width >= 0.95 * button.Bounds.Width && height >= 0.95 * button.Bounds.Height, string.Create(CultureInfo.InvariantCulture, $"under the finger the button is drawn at {width} x {height} of {button.Bounds.Size}"));

        window.MouseUp(spot, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Xunit.Assert.True(clicked, "the button was not clicked");
    }

    // The size of the button as drawn, with its transforms: Bounds is the size before them.
    private static (double Width, double Height) Drawn(Window window, Button button)
    {
        var corner = button.TranslatePoint(default, window)!.Value;
        return (button.TranslatePoint(new Point(button.Bounds.Width, 0), window)!.Value.X - corner.X,
            button.TranslatePoint(new Point(0, button.Bounds.Height), window)!.Value.Y - corner.Y);
    }

    private static Point Middle(Window window, Button button) => button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
}
