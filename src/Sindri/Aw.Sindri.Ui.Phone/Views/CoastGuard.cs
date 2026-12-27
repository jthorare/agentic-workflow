using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Input;
using Avalonia.Input.GestureRecognizers;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Aw.Sindri.Ui.Phone.Views;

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
    private static bool _stoppedBefore;

    // why: in points a second. Slower than this a list moves less than 5 points while a finger taps, and a person takes it to stand
    private const double Standing = 30;

    /// <summary>Gets or sets the clock a coast's age is read from.</summary>
    internal static TimeProvider Clock { get; set; } = TimeProvider.System;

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

        // why: Avalonia raises these also for a press that was handled. A class handler runs before the handlers of the element itself
        _ = InputElement.TappedEvent.AddClassHandler<Interactive>(static (_, e) => e.Handled |= _stopper is not null);
        _ = InputElement.HoldingEvent.AddClassHandler<Interactive>(static (_, e) => e.Handled |= _stopper is not null);

        // why: a tap right after the stopping one, in its place, counts as the second of a double tap
        _ = InputElement.DoubleTappedEvent.AddClassHandler<Interactive>(static (_, e) => e.Handled |= _stoppedBefore);
    }

    /// <summary>Takes note of a press, and says whether it stops a rolling scroller around what it touched.</summary>
    internal static bool Stops(PointerPressedEventArgs e)
    {
        _stoppedBefore = _stopper is not null;
        var rolls = e.Pointer.Type != PointerType.Mouse && e.Source is Visual touched
            && touched.GetSelfAndVisualAncestors().OfType<Interactive>().Any(static at => _drags.TryGetValue(at, out var drag) && drag.Rolls);
        _stopper = rolls ? e.Pointer : null;
        return rolls;
    }

    /// <summary>Whether <paramref name="pointer"/> is the finger that stopped a roll: its lift is nobody's too.</summary>
    internal static bool Stopped(IPointer pointer) => ReferenceEquals(pointer, _stopper);

    private static void Ended(Interactive at, ScrollGestureEndedEventArgs e)
    {
        if (ReferenceEquals(at, e.Source) && _drags.TryGetValue(at, out var drag) && drag.Id == e.Id)
        {
            drag.Speed = 0;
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
            (drag.Id, drag.Path, drag.Back, drag.Speed) = (e.Id, new FingerPath(), false, 0);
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
            drag.Speed = drag.Back ? 0 : new Vector(across ? e.Inertia.X : 0, down ? e.Inertia.Y : 0).Length;
            drag.Since = Clock.GetTimestamp();
        }
    }

    private sealed class Drag
    {
        internal int Id { get; set; }

        internal FingerPath Path { get; set; } = new();

        internal bool Back { get; set; }

        // the coast's speed at the lift, or 0 once there is no coast
        internal double Speed { get; set; }

        internal long Since { get; set; }

        // why: the way Avalonia itself slows a coast down
        internal bool Rolls => Speed * Math.Pow(ScrollGestureRecognizer.InertialResistance, Clock.GetElapsedTime(Since).TotalSeconds) > Standing;
    }
}
