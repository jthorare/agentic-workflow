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
        var before = Area(button, window);

        window.MouseDown(spot, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        // why: a pressed button draws itself a little smaller, so its corner moves under a point
        var held = Area(button, window);
        Xunit.Assert.True(Math.Abs(held.Top - before.Top) <= 1 && Math.Abs(held.Left - before.Left) <= 1, $"the button was at {before}, and under the finger it is at {held}");

        window.MouseUp(spot, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Xunit.Assert.True(clicked, "the button was not clicked");
    }

    private static Rect Area(Control control, Window window) => new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);
}
