using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Input.GestureRecognizers;
using Avalonia.Interactivity;
using Avalonia.Threading;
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
    private static InputElement? _held;
    private static Action? _again;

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

    /// <summary>
    /// Whether a press stops a rolling list around what it touched. The finger is then given to that list, so that it can roll it on and
    /// nothing under it takes a tap, a double tap or a long press: controls hear their own gestures before any handler of the app could.
    /// </summary>
    internal static bool Stops(PointerPressedEventArgs e)
    {
        var after = _stopper is not null;
        var list = e.Pointer.Type == PointerType.Mouse ? null : (e.Source as Visual)?.GetSelfAndVisualAncestors().OfType<InputElement>()
            .FirstOrDefault(static at => _drags.TryGetValue(at, out var drag) && drag.Rolls(at));
        (_stopper, _held) = (list is null ? null : e.Pointer, list);
        if (list is not null)
        {
            e.Pointer.Capture(list);
            return true;
        }

        return after && e.ClickCount % 2 == 0 && PressAgain(e);
    }

    // why: a press right after the stopping one, in its place, is the second of a double tap to Avalonia, which then times no long press and
    // raises no tap. So it is made again as a first press, once this one is over. The result says that this one is nobody's.
    private static bool PressAgain(PointerPressedEventArgs e)
    {
        if (e.Source is not Visual on || TopLevel.GetTopLevel(on) is not { } root)
        {
            return false;
        }

        var first = new PointerPressedEventArgs(e.Source, e.Pointer, root, e.GetPosition(root), e.Timestamp, e.Properties, e.KeyModifiers);
        _again = () =>
        {
            _again = null;

            // a press made for a finger that has lifted, or for a control that is gone, would never be let go
            if (e.Pointer.Captured is not null && TopLevel.GetTopLevel(on) is not null)
            {
                ((Interactive)on).RaiseEvent(first);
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

        // why: the way Avalonia itself slows a coast down. A direction of a scroller counts while the list, or one around it that takes the coast over,
        // has room that way: nothing moves at an end, however fast the finger was
        internal bool Rolls(InputElement list)
        {
            var left = Math.Pow(ScrollGestureRecognizer.InertialResistance, Clock.GetElapsedTime(Since).TotalSeconds);
            // a recognizer of the app's own, as the terminal's, moves what no offset shows: only its end says that it stands
            if (list is not ScrollContentPresenter)
            {
                return Speed.Length * left > Standing;
            }

            return list.GetSelfAndVisualAncestors().OfType<ScrollContentPresenter>().Any(at => new Vector(
                Room(Speed.X, at.Offset.X, at.Extent.Width - at.Viewport.Width),
                Room(Speed.Y, at.Offset.Y, at.Extent.Height - at.Viewport.Height)).Length * left > Standing);
        }

        private static double Room(double speed, double offset, double most) => (speed > 0 ? offset < most - 0.5 : offset > 0.5) ? speed : 0;
    }
}
