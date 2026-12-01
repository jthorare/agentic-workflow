using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Aw.Sindri.Ui.Views.Reviews;

#pragma warning disable MA0182 // why: ReviewsPage.axaml places it, which the analyzer cannot see
/// <summary>A PR row of the Reviews list (#2791): a frame the keyboard focuses; invoking it (Enter, or a screen reader or the UI driver through its automation peer) opens the PR's review page.</summary>
internal sealed class ReviewRowFrame : Border
{
    /// <summary>Raised by <see cref="Invoke"/>; the page opens the row's review page.</summary>
    internal static readonly RoutedEvent<RoutedEventArgs> InvokedEvent = RoutedEvent.Register<ReviewRowFrame, RoutedEventArgs>("Invoked", RoutingStrategies.Bubble);

    /// <summary>Opens the row's review page, as Enter does.</summary>
    internal void Invoke() => RaiseEvent(new RoutedEventArgs(InvokedEvent));

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new ReviewRowFrameAutomationPeer(this);
}
#pragma warning restore MA0182
