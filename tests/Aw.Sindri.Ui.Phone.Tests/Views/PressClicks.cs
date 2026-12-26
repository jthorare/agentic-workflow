using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A press of a finger on a button: the button must stay where it was while the finger is down, and the release must click it.</summary>
internal static class PressClicks
{
    public static void Assert(Window window, Button button, Point spot)
    {
        var clicked = false;
        button.AddHandler(Button.ClickEvent, (_, _) => clicked = true);
        // why: without its transition the pressed picture is there at once, so this always reads the pressed button, never one part way (#6787)
        button.Transitions = null;
        var before = Middle(window, button);

        window.MouseDown(spot, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        // why: a pressed button draws itself a little smaller about its middle, its corners move (2.8 points on a
        // button 280 wide, more the wider it is), its middle does not
        var held = Middle(window, button);
        Xunit.Assert.True(button.IsPressed, "the button is not pressed: the finger didn't reach it");
        Xunit.Assert.True(Math.Abs(held.Y - before.Y) <= 1 && Math.Abs(held.X - before.X) <= 1, $"the button's middle was at {before}, and under the finger it is at {held}");

        window.MouseUp(spot, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Xunit.Assert.True(clicked, "the button was not clicked");
    }

    private static Point Middle(Window window, Button button) => button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
}
