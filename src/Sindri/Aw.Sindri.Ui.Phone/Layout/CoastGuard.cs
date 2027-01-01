using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Input.GestureRecognizers;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Aw.Sindri.Ui.Phone.Layout;

/// <summary>
/// Ends a coast that starts against the finger, in every scroller of the phone app (#6900). Avalonia 12.1.4 and 12.1.6 fit a curve to the last
/// move times, and after a hard brake the speed it reads there can point backwards. A class handler runs before the handlers that move a
/// page, so not one frame of such a coast is seen.
/// It also knows which scrollers still roll, so that the finger that stops one presses nothing (#6938).
/// </summary>
internal static class CoastGuard
{
    private static readonly ConditionalWeakTable<Interactive, Drag> _drags = [];
    private static bool _watching;
    private static IPointer? _stopper;
    private static InputElement? _held;
    private static Action? _again;
    private static PointerPressedEventArgs? _replayed;
    private static int _stopCount;   // how many clicks of the running chain went to stopping a roll

    // why: in points a second. Slower than this a list moves less than 5 points while a finger taps, and a person takes it to stand
    private const double Standing = 30;

    /// <summary>Gets or sets the clock a coast's age is read from.</summary>
    internal static TimeProvider Clock { get; set; } = TimeProvider.System;

    /// <summary>Gets or sets how a job is put off until the event in hand is over.</summary>
    internal static Action<Action> Later { get; set; } = static job => Dispatcher.UIThread.Post(job, DispatcherPriority.Send);

    /// <summary>Watches every scroll gesture from now on.</summary>
    internal static void Watch()
    {
        if (_watching)
        {
            return;
        }

        _watching = true;
        _ = InputElement.ScrollGestureEvent.AddClassHandler<Interactive>(Scrolled);
        _ = InputElement.ScrollGestureInertiaStartingEvent.AddClassHandler<Interactive>(Lifted);
        _ = InputElement.ScrollGestureEndedEvent.AddClassHandler<Interactive>(Ended);

        // why: the stopping touch is the list's own, so its tap and long press are raised there; nothing above the list hears them either
        _ = InputElement.TappedEvent.AddClassHandler<ScrollContentPresenter>(static (at, e) => e.Handled |= e.Pointer == _stopper);
        _ = InputElement.HoldingEvent.AddClassHandler<ScrollContentPresenter>(static (_, e) => e.Handled |= ReferenceEquals(e.Source, _held));
    }

    /// <summary>Tracks terminal history, which can move without changing the scroll offset.</summary>
    /// <param name="list">What the recognizer is on.</param>
    /// <param name="canScroll">Whether it has more in the direction of this vertical speed.</param>
    internal static void WatchHistory(InputElement list, Func<double, bool> canScroll) => _drags.GetOrCreateValue(list).CanScrollHistory = canScroll;

    /// <summary>
    /// Whether a press stops a rolling list around what it touched. The finger is then given to that list, so that it can roll it on and
    /// nothing under it takes a tap, a double tap or a long press: controls hear their own gestures before any handler of the app could.
    /// </summary>
    internal static bool Stops(PointerPressedEventArgs e)
    {
        // why: the press made again comes by here too, and it is already counted
        if (ReferenceEquals(e, _replayed))
        {
            return false;
        }

        var list = RollingAround(e);
        (_stopper, _held) = (list is null ? null : e.Pointer, list);
        if (list is not null)
        {
            _stopCount = e.ClickCount;
            e.Pointer.Capture(list);
            return true;
        }

        if (e.ClickCount <= _stopCount)
        {
            _stopCount = 0;
        }

        return _stopCount > 0 && PressAgain(e, e.ClickCount - _stopCount);
    }

    private static InputElement? RollingAround(PointerPressedEventArgs e) => e.Pointer.Type == PointerType.Mouse
        ? null
        : (e.Source as Visual)?.GetSelfAndVisualAncestors().OfType<InputElement>().FirstOrDefault(static at => _drags.TryGetValue(at, out var drag) && drag.Rolls(at));

    // why: a press after the stopping one, in its place, is to Avalonia one click further than the person made: the next one times no long
    // press and raises no tap, and the one after it makes no double tap. So it is made again with the count it has for the person, once this
    // one is over. The result says that this one is nobody's.
    private static bool PressAgain(PointerPressedEventArgs e, int clicks)
    {
        if (e.Source is not Visual on || TopLevel.GetTopLevel(on) is not { } root)
        {
            return false;
        }

        var replay = new PointerPressedEventArgs(e.Source, e.Pointer, root, e.GetPosition(root), e.Timestamp, e.Properties, e.KeyModifiers, clicks);
        _again = () =>
        {
            _again = null;

            // a press made for a finger that has lifted, or for a control that is gone, would never be let go
            if (e.Pointer.Captured is not null && TopLevel.GetTopLevel(on) is not null)
            {
                // Keep the event (and its page) only while routing it.
                _replayed = replay;
                try
                {
                    ((Interactive)on).RaiseEvent(replay);
                }
                finally
                {
                    _replayed = null;
                }
            }
        };
        Later(static () => _again?.Invoke());
        return true;
    }

    /// <summary>
    /// Tells of a lift. A press that still waits to be made again is made first: on a busy phone the lift can come before its turn.
    /// </summary>
    /// <returns>Whether <paramref name="pointer"/> is the finger that stopped a roll.</returns>
    internal static bool Lifts(IPointer pointer)
    {
        _again?.Invoke();
        return Stopped(pointer);
    }

    /// <summary>Whether <paramref name="pointer"/> is the finger that stopped a roll.</summary>
    internal static bool Stopped(IPointer pointer) => ReferenceEquals(pointer, _stopper);

    private static void Ended(Interactive at, ScrollGestureEndedEventArgs e)
    {
        if (ReferenceEquals(at, e.Source) && _drags.TryGetValue(at, out var drag) && drag.Id == e.Id)
        {
            drag.Speed = default;
        }
    }

    // only where the gesture is raised: further up the same event comes by again
    private static void Scrolled(Interactive at, ScrollGestureEventArgs e)
    {
        if (!ReferenceEquals(at, e.Source))
        {
            return;
        }

        var drag = _drags.GetOrCreateValue(at);
        if (drag.Id != e.Id)
        {
            (drag.Id, drag.Path, drag.Back, drag.Speed) = (e.Id, new FingerPath(), false, default);
        }

        if (drag.Back)
        {
            // the recognizer ends the gesture itself, so those who wait for its end still hear it
            (e.ShouldEndScrollGesture, e.Handled) = (true, true);
            return;
        }

        drag.Path.Moved(e.Delta);
    }

    private static void Lifted(Interactive at, ScrollGestureInertiaStartingEventArgs e)
    {
        if (ReferenceEquals(at, e.Source) && at is InputElement source && _drags.TryGetValue(at, out var drag) && drag.Id == e.Id)
        {
            // the recognizers say which way the page scrolls: a scroller's presenter binds its own to the scroller's two directions
            var scrolls = source.GestureRecognizers.OfType<ScrollGestureRecognizer>().ToList();
            var across = scrolls.Exists(static r => r.CanHorizontallyScroll);
            var down = scrolls.Exists(static r => r.CanVerticallyScroll);
            drag.Back = drag.Path.Against(e.Inertia, across, down);
            drag.Speed = drag.Back ? default : new Vector(across ? e.Inertia.X : 0, down ? e.Inertia.Y : 0);
            drag.Since = Clock.GetTimestamp();
        }
    }

    private sealed class Drag
    {
        internal int Id { get; set; }

        internal FingerPath Path { get; set; } = new();

        internal bool Back { get; set; }

        // the coast's speed at the lift, or none once there is no coast
        internal Vector Speed { get; set; }

        internal long Since { get; set; }

        // Terminal history can scroll even when the picture fits the viewport.
        internal Func<double, bool>? CanScrollHistory { get; set; }

        // why: the way Avalonia itself slows a coast down. A direction of a scroller counts while the list, or one around it that takes the coast over,
        // has room that way: nothing moves at an end, however fast the finger was
        internal bool Rolls(InputElement list)
        {
            var left = Math.Pow(ScrollGestureRecognizer.InertialResistance, Clock.GetElapsedTime(Since).TotalSeconds);
            return list.GetSelfAndVisualAncestors().OfType<ScrollContentPresenter>().Any(at => new Vector(
                Room(Speed.X, at.Offset.X, at.Extent.Width - at.Viewport.Width),
                CanScrollHistory?.Invoke(Speed.Y) == true ? Speed.Y : Room(Speed.Y, at.Offset.Y, at.Extent.Height - at.Viewport.Height)).Length * left > Standing);
        }

        private static double Room(double speed, double offset, double most) => (speed > 0 ? offset < most - 0.5 : offset > 0.5) ? speed : 0;
    }
}
