using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.GestureRecognizers;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>
/// Why a test's finger holds still before it lifts (#6860). Avalonia fits a curve to the last move times, and one stall among quick moves
/// turns the speed around: a finger that went right coasts left. The times are given here, so no machine's clock decides them.
/// </summary>
[Trait("Lane", "unit")]
public sealed class CoastDirectionTests
{
    // the recognizer counts a delta as where the finger was pressed minus where it is: a finger going right coasts below zero
    [Theory]
    [InlineData(0, -1)]
    [InlineData(20, 1)]
    public Task A_stall_between_two_quick_moves_turns_the_coast_around(int stall, int sign) => HeadlessUnitTestSession
        .GetOrStartForAssembly(typeof(CoastDirectionTests).Assembly)
        .Dispatch(
            () =>
            {
                var finger = new TimedFinger();
                var area = new Border();
                area.GestureRecognizers.Add(finger);
                var coast = default(Vector);
                area.AddHandler(InputElement.ScrollGestureInertiaStartingEvent, (_, e) => coast = e.Inertia);

                // 20 moves of 5 to the right, 1 ms apart, and the stall after the 15th
                finger.Drag(area, Enumerable.Range(1, 20).Select(step => (X: 5d * step, At: (ulong)(1000 + step + (step > 15 ? stall - 1 : 0)))));

                Assert.Equal(sign, Math.Sign(coast.X));
                return true;
            },
            TestContext.Current.CancellationToken);

    private sealed class TimedFinger : ScrollGestureRecognizer
    {
        public TimedFinger()
        {
            CanHorizontallyScroll = true;
            IsScrollInertiaEnabled = true;
            ScrollStartDistance = 5;
        }

        public void Drag(Visual root, IEnumerable<(double X, ulong At)> moves)
        {
            using var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Touch, isPrimary: true);
            var down = new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed);
            PointerPressed(new PointerPressedEventArgs(root, pointer, root, default, 1000, down, KeyModifiers.None));
            var (x, at) = (0d, 1000UL);
            foreach (var move in moves)
            {
                (x, at) = move;
                PointerMoved(new PointerEventArgs(InputElement.PointerMovedEvent, root, pointer, root, new Point(x, 0), at, down, KeyModifiers.None));
            }

            var up = new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased);
            PointerReleased(new PointerReleasedEventArgs(root, pointer, root, new Point(x, 0), at + 1, up, KeyModifiers.None, MouseButton.Left));
        }
    }
}
