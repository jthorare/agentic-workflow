using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using Aw.Kernel.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>
/// What a test's finger needs around it. A touch lands on the last frame drawn, and a scroller coasts on the real clock after a finger
/// that lifts while moving: a test that touches again at once lands where something was, not where it is (#6799).
/// </summary>
internal static class Fingers
{
    // why: a scroller takes the finger to have stopped when its last move is more than 40 ms old at the lift, so a longer hold only makes that surer
    private static readonly TimeSpan _still = TimeSpan.FromMilliseconds(50);

    /// <summary>Drags from <paramref name="from"/> by <paramref name="by"/>, holds still, lifts: the speed at the lift is zero and nothing coasts.</summary>
    internal static void Swipe(Window window, Point from, Vector by)
    {
        var coasted = false;
        void Coasting(object? sender, RoutedEventArgs e) => coasted = true;
        window.AddHandler(InputElement.ScrollGestureInertiaStartingEvent, Coasting, handledEventsToo: true);
        // why: headless ticks the render timer once before it sends a press, and that may draw a frame that was already waiting
        Draw(window);
        var finger = window.TouchBegin(from);
        for (var step = 1; step <= 20; step++)
        {
            window.TouchMove(finger, from + (by * (step / 20d)));
        }

        // why: headless stamps each move with its own real clock, and a stall between two moves can turn the coast backwards (#6860)
        RealTime.Sleep(_still);
        window.TouchEnd(finger, from + by);
        window.RemoveHandler(InputElement.ScrollGestureInertiaStartingEvent, Coasting);
        Assert.False(coasted, "the scroller coasted after a finger that held still");
        Draw(window);
    }

    /// <summary>The middle of <paramref name="target"/> in the window: where a finger aims.</summary>
    internal static Point Middle(Window window, Control target)
    {
        // why: under load a layout may still be waiting, and the headless input runs it before it sends the press: the button would move from under the aim
        Dispatcher.UIThread.RunJobs();
        return target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;
    }

    /// <summary>
    /// Returns when what is on the screen now has been drawn. A hit test reads the last frame drawn, so a test calls this before it aims or
    /// hit-tests. The headless input (TouchBegin, TouchMove, TouchEnd, MouseDown) already ticks the render timer before it sends.
    /// </summary>
    internal static void Draw(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        // why: one tick may draw a frame that was already waiting, from before the last layout or scroll
        var frame = ElementComposition.GetElementVisual(window)!.Compositor.RequestCompositionBatchCommitAsync();
        for (var tick = 0; !frame.Rendered.IsCompleted; tick++)
        {
            Assert.True(tick < 10, "the window's frame was not drawn in 10 ticks of the render timer");
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }
    }
}
