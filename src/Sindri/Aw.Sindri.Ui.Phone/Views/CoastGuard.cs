using System.Runtime.CompilerServices;
using Avalonia.Input;
using Avalonia.Input.GestureRecognizers;
using Avalonia.Interactivity;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>
/// Ends a coast that starts against the finger, in every scroller of the phone app (#6900). Avalonia 12.1.4 fits a curve to the last
/// move times, and after a hard brake the speed it reads there can point backwards. A class handler runs before the handlers that move a
/// page, so not one frame of such a coast is seen.
/// </summary>
internal static class CoastGuard
{
    private static readonly ConditionalWeakTable<Interactive, Drag> _drags = [];
    private static bool _watching;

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
            (drag.Id, drag.Path, drag.Back) = (e.Id, new FingerPath(), false);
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
            drag.Back = drag.Path.Against(
                e.Inertia,
                scrolls.Exists(static r => r.CanHorizontallyScroll),
                scrolls.Exists(static r => r.CanVerticallyScroll));
        }
    }

    private sealed class Drag
    {
        internal int Id { get; set; }

        internal FingerPath Path { get; set; } = new();

        internal bool Back { get; set; }
    }
}
