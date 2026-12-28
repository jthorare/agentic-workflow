using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>The right-side Board Settings &amp; Stage Workflows panel (issue 5524): Auto-move toggle, quick-add column-to-workflow form, and Pause/Resume/Remove controls.</summary>
internal sealed partial class BoardSettingsPanel : UserControl
{
    private Control? _opener;

    public BoardSettingsPanel()
    {
        InitializeComponent();
        BoardSettingsRoot.PropertyChanged += OnShown;
    }

    // why: Escape reaches the board only from a control inside it, so the open panel takes the focus and gives it back when it goes
    private void OnShown(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != IsVisibleProperty)
        {
            return;
        }

        if (e.NewValue is true)
        {
            _opener = Held;
            var how = _opener?.Classes.Contains(":focus-visible") == true ? NavigationMethod.Tab : NavigationMethod.Unspecified;
            Dispatcher.UIThread.Post(() => SettingsCloseButton.Focus(how));
        }
        else
        {
            Dispatcher.UIThread.Post(ReturnFocus, DispatcherPriority.Loaded);
        }
    }

    private Control? Held => TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Control;

    // A click elsewhere that closed the panel left the focus on what was clicked: that one keeps it.
    private void ReturnFocus()
    {
        var opener = _opener;
        _opener = null;
        if (Held is { IsEffectivelyVisible: true } and not TopLevel)
        {
            return;
        }

        var next = opener is { IsEffectivelyVisible: true } && TopLevel.GetTopLevel(opener) is not null
            ? opener
            : this.FindAncestorOfType<BoardView>()?.FindControl<Button>("BoardSettingsButton");
        _ = next?.Focus(NavigationMethod.Tab);
    }

    private BoardHubViewModel? Hub => DataContext as BoardHubViewModel;

    private static BoardBindingItemViewModel? BindingItem(object? sender) =>
        sender is StyledElement { DataContext: BoardBindingItemViewModel item } ? item : null;

    private void OnClose(object? sender, RoutedEventArgs e) => Hub?.CloseSettings();

    private void OnSaveName(object? sender, RoutedEventArgs e) => _ = Hub?.SaveNameAsync(CancellationToken.None);

    private void OnNameKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Hub is { CanSaveLayout: true } hub)
        {
            e.Handled = true;
            _ = hub.SaveNameAsync(CancellationToken.None);
        }
    }

    private void OnRenameColumn(object? sender, RoutedEventArgs e) => _ = Hub?.RenameColumnAsync(CancellationToken.None);

    private void OnColumnNameKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Hub is { CanRenameColumn: true } hub)
        {
            e.Handled = true;
            _ = hub.RenameColumnAsync(CancellationToken.None);
        }
    }

    private void OnPickIcon(object? sender, RoutedEventArgs e)
    {
        if (sender is StyledElement { DataContext: string icon })
        {
            _ = Hub?.SetIconAsync(icon, CancellationToken.None);
        }
    }

    private void OnSaveIcon(object? sender, RoutedEventArgs e) => _ = Hub?.SetIconAsync(Hub.DraftIcon, CancellationToken.None);

    private void OnClearIcon(object? sender, RoutedEventArgs e) => _ = Hub?.SetIconAsync(icon: null, CancellationToken.None);

    private void OnIconKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Hub is { CanSaveLayout: true } hub)
        {
            e.Handled = true;
            _ = hub.SetIconAsync(hub.DraftIcon, CancellationToken.None);
        }
    }

    private void OnFollowAssignments(object? sender, RoutedEventArgs e) => _ = Hub?.FollowAssignments(CancellationToken.None);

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
