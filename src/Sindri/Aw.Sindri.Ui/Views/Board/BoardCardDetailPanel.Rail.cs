using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>Where the keys go in the side rail (<see cref="BoardCardDetailPanel"/>, continued; issue 6774): to Start or Resume when a card is opened, to the terminal once the agent is back.</summary>
internal sealed partial class BoardCardDetailPanel
{
    private BoardHubViewModel? _followed;
    private bool _offerKeys;

    private void FollowRail()
    {
        if (_followed is { } old)
        {
            old.RailTakesKeys -= OnRailTakesKeys;
            old.PropertyChanged -= OnHubChanged;
        }

        _followed = Hub;
        if (_followed is { } hub)
        {
            hub.RailTakesKeys += OnRailTakesKeys;
            hub.PropertyChanged += OnHubChanged;
        }
    }

    // the terminal shows only after this layout pass, so the focus is asked for once it did
    private void OnRailTakesKeys(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() => _ = DetailChatTerminal.Focus(NavigationMethod.Tab), DispatcherPriority.Background);

    // why: once per opened card, so a later read of the board never takes the keys away from where the person put them
    private void OnHubChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(BoardHubViewModel.SelectedCard), StringComparison.Ordinal))
        {
            _offerKeys = true;
            return;
        }

        if (_followed is not { } hub || !_offerKeys)
        {
            return;
        }

        if (hub.HasRailScreen && !hub.ShowRailBar)
        {
            _offerKeys = false;   // opened on a live terminal: an agent that ends later takes no keys from where they are
        }
        else if (RailAction(hub) is { } button)
        {
            _offerKeys = false;
            Dispatcher.UIThread.Post(() => _ = button.Focus(NavigationMethod.Tab), DispatcherPriority.Background);
        }
    }

    // the button is off while the call runs, which drops the focus: a refused press gives it back
    private async Task PressRail(Button? button)
    {
        var had = button?.IsFocused == true;
        if (Hub is not { } hub)
        {
            return;
        }

        await hub.PressRail(CancellationToken.None).ConfigureAwait(true);
        if (had && button is { IsEffectivelyVisible: true })
        {
            _ = button.Focus(NavigationMethod.Tab);
        }
    }

    private Button? RailAction(BoardHubViewModel hub) =>
        hub.ShowRailBar ? DetailRailResume
        : hub.ShowRailEmpty && hub.ShowRailButton ? DetailRailButton
        : null;
}
