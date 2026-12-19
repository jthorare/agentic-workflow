using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>Clawban-style Quick Action button and menu handlers (<see cref="BoardView"/>, continued).</summary>
internal sealed partial class BoardView
{
    private void OnQuickActionMenu(object? sender, RoutedEventArgs e)
    {
        if (sender is Button button && Card(sender) is { IsDraggable: true } card)
        {
            OpenQuickActionMenu(button, card);
        }
    }

    internal static void OpenQuickActionMenu(Button button, BoardCardViewModel card)
    {
        var actions = card.QuickActionMenuItems;
        if (actions.Count == 0 || card.IsRunningQuickAction)
        {
            return;
        }

        var menu = new ContextMenu();
        foreach (var action in actions)
        {
            var chosen = action;
            var item = new MenuItem
            {
                Header = chosen.Label,
                IsEnabled = chosen.IsEnabledFor(card),
            };
            if (chosen.Tooltip.Length > 0)
            {
                ToolTip.SetTip(item, chosen.Tooltip);
            }

            item.Click += (_, _) => _ = card.ExecuteQuickActionAsync(chosen, CancellationToken.None);
            _ = menu.Items.Add(item);
        }

        menu.Open(button);
    }

#pragma warning disable MA0155 // why: an Avalonia RoutedEvent handler returns void, so it can only be async void
    private async void OnQuickActionPrimary(object? sender, RoutedEventArgs e)
    {
        if (Card(sender) is { } card)
        {
            await card.RunPrimaryQuickActionAsync(CancellationToken.None).ConfigureAwait(true);
        }
    }
#pragma warning restore MA0155
}
