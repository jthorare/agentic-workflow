using Avalonia;
using Avalonia.Input;
using Avalonia.Input.GestureRecognizers;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>A finger whose move times are the test's own, so that no machine's clock decides the speed at the lift.</summary>
internal sealed class TimedFinger : ScrollGestureRecognizer
{
    internal TimedFinger()
    {
        CanVerticallyScroll = true;
        IsScrollInertiaEnabled = true;
        ScrollStartDistance = 5;
    }

    /// <summary>Presses, moves through <paramref name="ys"/> one every 16 ms, and lifts. A press also ends a coast still running.</summary>
    internal void Drag(Visual root, IEnumerable<double> ys)
    {
        using var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Touch, isPrimary: true);
        var down = new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed);
        PointerPressed(new PointerPressedEventArgs(root, pointer, root, default, 1000, down, KeyModifiers.None));
        var (y, at) = (0d, 1000UL);
        foreach (var next in ys)
        {
            (y, at) = (next, at + 16);
            PointerMoved(new PointerEventArgs(InputElement.PointerMovedEvent, root, pointer, root, new Point(0, y), at, down, KeyModifiers.None));
        }

        var up = new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased);
        PointerReleased(new PointerReleasedEventArgs(root, pointer, root, new Point(0, y), at + 1, up, KeyModifiers.None, MouseButton.Left));
    }
}
