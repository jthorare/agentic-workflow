using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Aw.Sindri.Ui.Views.Reviews;

#pragma warning disable MA0182 // why: ReviewsPage.axaml places it, which the analyzer cannot see
/// <summary>A PR row of the Reviews list (#2791): a frame the keyboard focuses; invoking it (Enter, or a screen reader or the UI driver through its automation peer) opens the PR's review page.</summary>
internal sealed class ReviewRowFrame : Border
{
    /// <summary>Raised by <see cref="Invoke"/>; the page opens the row's review page.</summary>
    internal static readonly RoutedEvent<RoutedEventArgs> InvokedEvent = RoutedEvent.Register<ReviewRowFrame, RoutedEventArgs>("Invoked", RoutingStrategies.Bubble);

    /// <summary>Opens the row's review page, as Enter does.</summary>
    internal void Invoke() => RaiseEvent(new RoutedEventArgs(InvokedEvent));

    /// <summary>Makes the frame; a left click on it opens the PR even when a parent list's selection handling has marked the release handled.</summary>
    public ReviewRowFrame()
    {
        AddHandler(PointerReleasedEvent, OnReleased, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    // A left click on the row opens the PR, as Enter does; a click that landed on a button inside the row is that control's own.
    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton == MouseButton.Left && new Rect(Bounds.Size).Contains(e.GetPosition(this))
            && !(e.Source is Visual source && source.GetSelfAndVisualAncestors().TakeWhile(v => !ReferenceEquals(v, this)).Any(v => v is Button)))
        {
            Invoke();
        }
    }

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new ReviewRowFrameAutomationPeer(this);
}
#pragma warning restore MA0182
