using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>
/// Whether a finger is down in the window. A tap on a button takes the focus before it clicks, so a page that moves with the focus waits until
/// the finger is up, the touch is cancelled or what it went down on is gone.
/// </summary>
/// <param name="up">What to do after that.</param>
internal sealed class Finger(Action up)
{
    private TopLevel? _window;
    private Control? _on;

    /// <summary>Gets a value indicating whether a finger is down.</summary>
    internal bool IsDown { get; private set; }

    internal void Watch(TopLevel? window)
    {
        _window = window;
        _window?.AddHandler(InputElement.PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel);
        _window?.AddHandler(InputElement.PointerReleasedEvent, OnReleased, handledEventsToo: true);
        _window?.AddHandler(InputElement.PointerCaptureLostEvent, OnCancelled, handledEventsToo: true);
    }

    internal void Stop()
    {
        _window?.RemoveHandler(InputElement.PointerPressedEvent, OnPressed);
        _window?.RemoveHandler(InputElement.PointerReleasedEvent, OnReleased);
        _window?.RemoveHandler(InputElement.PointerCaptureLostEvent, OnCancelled);
        _window?.LayoutUpdated -= OnLayout;
        (_window, _on, IsDown) = (null, null, false);
    }

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        (_on, IsDown) = (e.Source as Control, true);
        _window?.LayoutUpdated -= OnLayout;
        _window?.LayoutUpdated += OnLayout;
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e) => LetGo();

    private void OnCancelled(object? sender, PointerCaptureLostEventArgs e) => LetGo();

    // why: a button that goes away under the finger gets no release
    private void OnLayout(object? sender, EventArgs e)
    {
        if (_on is { } on && (TopLevel.GetTopLevel(on) is null || !on.IsEffectivelyVisible))
        {
            LetGo();
        }
    }

    private void LetGo()
    {
        _window?.LayoutUpdated -= OnLayout;
        (_on, IsDown) = (null, false);
        // why: after the click that a release makes
        Dispatcher.UIThread.Post(up);
    }
}
