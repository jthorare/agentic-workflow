using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>A long page in a scroller, a <see cref="TimedFinger"/> on it, and what the gesture said.</summary>
internal sealed class CoastingPage : IDisposable
{
    private readonly Border _page = new() { Height = 4000 };
    private readonly TimedFinger _finger = new();
    private readonly ScrollViewer _scroller;
    private readonly Window _window;
    private bool _coasting;

    internal CoastingPage()
    {
        _scroller = new ScrollViewer { Content = _page };
        _window = new Window { Width = 381, Height = 600, Content = _scroller };
        _window.Show();
        Dispatcher.UIThread.RunJobs();
        _page.AddHandler(InputElement.ScrollGestureInertiaStartingEvent, (_, _) => _coasting = true, handledEventsToo: true);
        _page.AddHandler(InputElement.ScrollGestureEndedEvent, (_, _) => Ended++, handledEventsToo: true);
        _page.GestureRecognizers.Add(_finger);
    }

    internal int Ended { get; private set; }

    internal double Offset => _scroller.Offset.Y;

    /// <summary>Drags from the middle of the page and returns the offset at the lift.</summary>
    internal double Swipe(IReadOnlyList<Point> moves)
    {
        // why: Avalonia gives no coast when 40 ms of real time pass between the last move and the lift: such a drag is made again
        for (var attempt = 0; !_coasting && attempt < 50; attempt++)
        {
            _scroller.Offset = new Vector(0, 2000);
            Ended = 0;
            Dispatcher.UIThread.RunJobs();
            _finger.Drag(_page, moves);
        }

        Assert.True(_coasting, "no drag of 50 coasted");
        return Offset;
    }

    internal async Task UntilItMovesOrEnds(double lifted)
    {
        // the count only ends a hang
        for (var frame = 0; Ended == 0 && Offset == lifted && frame < 5000; frame++)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(1, TestContext.Current.CancellationToken);
        }
    }

    public void Dispose()
    {
        // a press ends a coast that still runs
        _finger.Drag(_page, []);
        _window.Close();
    }
}
