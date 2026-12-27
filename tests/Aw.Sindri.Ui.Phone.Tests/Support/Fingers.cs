using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>
/// What a test's finger needs around it. A touch lands on the last frame drawn, and a scroller keeps coasting on the real clock after a
/// finger lifts: a test that touches again at once lands where something was, not where it is (#6799).
/// </summary>
internal static class Fingers
{
    /// <summary>Drags from <paramref name="from"/> by <paramref name="by"/> and returns when <paramref name="scroller"/> is at rest and drawn there.</summary>
    internal static async Task Swipe(Window window, ScrollViewer scroller, Point from, Vector by)
    {
        var (coasting, ended) = (false, false);
        scroller.AddHandler(InputElement.ScrollGestureInertiaStartingEvent, (_, _) => coasting = true, handledEventsToo: true);
        scroller.AddHandler(InputElement.ScrollGestureEndedEvent, (_, _) => ended = true, handledEventsToo: true);
        var finger = window.TouchBegin(from);
        for (var step = 1; step <= 20; step++)
        {
            window.TouchMove(finger, from + (by * (step / 20d)));
        }

        window.TouchEnd(finger, from + by);
        Dispatcher.UIThread.RunJobs();
        // why: the coast is the control's own, on its own stopwatch: the test waits for it to say it ended. The count only ends a hang
        for (var frame = 0; coasting && !ended && frame < 5000; frame++)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }

        Assert.True(!coasting || ended, "the scroller never came to rest");
        Draw(window);
    }

    /// <summary>The middle of <paramref name="target"/> in the window: where a finger aims.</summary>
    internal static Point Middle(Window window, Control target)
    {
        // why: under load a layout may still be waiting, and the headless input runs it before it sends the press: the button would move from under the aim
        Dispatcher.UIThread.RunJobs();
        return target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;
    }

    /// <summary>Returns when what is on the screen now has been drawn: a hit test, a press and a release read the last frame drawn.</summary>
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
