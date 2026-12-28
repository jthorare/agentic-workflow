using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>"Review" on a card (<see cref="BoardView"/>, continued; issue 7055): with several pull requests, a menu asks which one.</summary>
internal sealed partial class BoardView
{
#pragma warning disable MA0155 // why: an Avalonia RoutedEvent handler returns void, so it can only be async void
    private async void OnReview(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button || Card(sender) is not { } card)
        {
            return;
        }

        var pulls = await card.Review(CancellationToken.None).ConfigureAwait(true);
        if (pulls.Count == 0 || !button.IsEffectivelyVisible)
        {
            return;
        }

        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        foreach (var pull in pulls)
        {
            var item = new MenuItem { Header = new TextBlock { Text = card.ReviewChoice(pull) } };   // why: a plain header would eat the title's first underscore
            item.Click += (_, _) => card.ReviewPull(pull);
            _ = menu.Items.Add(item);
        }

        FlyoutBase.SetAttachedFlyout(button, menu);
        menu.ShowAt(button);
    }
#pragma warning restore MA0155
}
