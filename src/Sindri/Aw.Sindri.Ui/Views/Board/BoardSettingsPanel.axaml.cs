using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>The right-side Board Settings &amp; Stage Workflows panel (issue 5524): Auto-move toggle, quick-add column-to-workflow form, and Pause/Resume/Remove controls.</summary>
internal sealed partial class BoardSettingsPanel : UserControl
{
    public BoardSettingsPanel()
    {
        InitializeComponent();
    }

    private BoardHubViewModel? Hub => DataContext as BoardHubViewModel;

    private static BoardBindingItemViewModel? BindingItem(object? sender) =>
        sender is StyledElement { DataContext: BoardBindingItemViewModel item } ? item : null;

    private static BoardColumnEditItem? ColumnItem(object? sender) => sender is StyledElement { DataContext: BoardColumnEditItem item } ? item : null;

    private void OnClose(object? sender, RoutedEventArgs e) => Hub?.CloseSettings();

    private void OnFollowAssignments(object? sender, RoutedEventArgs e) => _ = Hub?.FollowAssignments(CancellationToken.None);
    private void OnPickIcon(object? sender, RoutedEventArgs e) { if (sender is StyledElement { DataContext: string icon }) { _ = Hub?.SetIconAsync(icon, CancellationToken.None); } }
    private void OnSaveName(object? sender, RoutedEventArgs e) => _ = Hub?.SaveNameAsync(CancellationToken.None);
    private void OnNameKeyDown(object? sender, KeyEventArgs e) { if (e.Key == Key.Enter && Hub is { CanSaveLayout: true } hub) { e.Handled = true; _ = hub.SaveNameAsync(CancellationToken.None); } }
    private void OnSaveIcon(object? sender, RoutedEventArgs e) { if (Hub is { } hub) { _ = hub.SetIconAsync(hub.DraftIcon, CancellationToken.None); } }
    private void OnClearIcon(object? sender, RoutedEventArgs e) => _ = Hub?.SetIconAsync(icon: null, CancellationToken.None);
    private void OnIconKeyDown(object? sender, KeyEventArgs e) { if (e.Key == Key.Enter && Hub is { CanSaveLayout: true } hub) { e.Handled = true; _ = hub.SetIconAsync(hub.DraftIcon, CancellationToken.None); } }
    private void OnAddColumn(object? sender, RoutedEventArgs e) => Hub?.AddDraftColumn();
    private void OnNewColumnKeyDown(object? sender, KeyEventArgs e) { if (e.Key == Key.Enter && Hub is { } hub) { e.Handled = true; hub.AddDraftColumn(); } }
    private void OnMoveColumnUp(object? sender, RoutedEventArgs e) { if (ColumnItem(sender) is { } item) { Hub?.MoveDraftColumn(item, -1); } }
    private void OnMoveColumnDown(object? sender, RoutedEventArgs e) { if (ColumnItem(sender) is { } item) { Hub?.MoveDraftColumn(item, 1); } }
    private void OnRemoveColumn(object? sender, RoutedEventArgs e) { if (ColumnItem(sender) is { } item) { Hub?.RemoveDraftColumn(item); } }
    private void OnSaveColumns(object? sender, RoutedEventArgs e) => _ = SaveColumns();

    // why: the refusal lands under the button, which may be below the window
    private async Task SaveColumns()
    {
        if (Hub is not { } hub) { return; }
        await hub.SaveColumnsAsync(CancellationToken.None).ConfigureAwait(true);
        if (hub.HasColumnsError) { Dispatcher.UIThread.Post(() => this.FindControl<TextBlock>("SettingsColumnsErrorText")?.BringIntoView(), DispatcherPriority.Loaded); }
    }

#pragma warning disable MA0155 // why: an Avalonia RoutedEvent handler returns void, so it can only be async void
    private async void OnAutoMoveChanged(object? sender, RoutedEventArgs e)
    {
        if (sender is ToggleSwitch toggle && Hub is { } hub)
        {
            var desired = toggle.IsChecked == true;
            if (hub.BoardAutoMove != desired)
            {
                await hub.SetAutoMoveAsync(desired, CancellationToken.None).ConfigureAwait(true);
                toggle.SetCurrentValue(ToggleButton.IsCheckedProperty, hub.BoardAutoMove);
            }
        }
    }

    private async void OnSaveBinding(object? sender, RoutedEventArgs e)
    {
        if (Hub is { } hub)
        {
            await hub.SaveBindingAsync(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnWorkflowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Hub is { CanSaveBinding: true } hub)
        {
            e.Handled = true;
            await hub.SaveBindingAsync(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnToggleBindingState(object? sender, RoutedEventArgs e)
    {
        if (BindingItem(sender) is { } item && Hub is { } hub)
        {
            await hub.ToggleBindingPausedAsync(item, CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnRemoveBinding(object? sender, RoutedEventArgs e)
    {
        if (BindingItem(sender) is { } item && Hub is { } hub)
        {
            await hub.RemoveBindingAsync(item, CancellationToken.None).ConfigureAwait(true);
        }
    }

    private void OnRequestArchiveBoard(object? sender, RoutedEventArgs e) => Hub?.RequestArchiveBoard();

    private void OnCancelArchiveBoard(object? sender, RoutedEventArgs e) => Hub?.CancelArchiveBoard();

    private async void OnConfirmArchiveBoard(object? sender, RoutedEventArgs e)
    {
        if (Hub is { } hub)
        {
            await hub.ConfirmArchiveBoardAsync(CancellationToken.None).ConfigureAwait(true);
        }
    }
#pragma warning restore MA0155
}
