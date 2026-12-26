using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>Where the keys go in the side rail (<see cref="BoardCardDetailPanel"/>, continued; issue 6774): to Start or Resume when a card is opened, to the terminal once the agent is back.</summary>
internal sealed partial class BoardCardDetailPanel
{
    private BoardHubViewModel? _followed;
    private bool _offerKeys;
    private IInputElement? _openedFrom;
    private bool _personActed;   // a key or a click since the card opened or the last press
    private readonly Dictionary<string, IInputElement?> _pressedFrom = new(StringComparer.Ordinal);

    private TopLevel? _watched;

    /// <inheritdoc/>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _watched = TopLevel.GetTopLevel(this);
        _watched?.AddHandler(KeyDownEvent, OnPersonActed, RoutingStrategies.Tunnel, handledEventsToo: true);
        _watched?.AddHandler(PointerPressedEvent, OnPersonActed, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _watched?.RemoveHandler(KeyDownEvent, OnPersonActed);
        _watched?.RemoveHandler(PointerPressedEvent, OnPersonActed);
        _watched = null;
    }

    private void OnPersonActed(object? sender, RoutedEventArgs e) => _personActed = true;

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
        Dispatcher.UIThread.Post(TakeKeys, DispatcherPriority.Background);

    // why: only while the keys are where they were at the press, or nowhere: a person who types elsewhere by now keeps typing there.
    // A button that goes off during a slow call drops the focus, and the shell then moves it to the page around this panel:
    // that is the app's move, so the terminal still gets the keys unless the person pressed a key or clicked meanwhile.
    private void TakeKeys()
    {
        // a Start on the column card opened the card with the keys still on that button
        var pressed = Hub?.SelectedCard is { } card ? _pressedFrom.GetValueOrDefault(card.Id) : null;
        if (Focused is not { } now || ReferenceEquals(now, pressed) || ReferenceEquals(now, _openedFrom)
            || (!_personActed && now is Visual around && around.IsVisualAncestorOf(this)))
        {
            _ = DetailChatTerminal.Focus(NavigationMethod.Tab);
        }
    }

    // why: once per opened card, and only while the keys are still where they were when it opened: a person who moved them keeps them
    private void OnHubChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(BoardHubViewModel.SelectedCard), StringComparison.Ordinal))
        {
            _offerKeys = true;
            _openedFrom = Focused;
            _personActed = false;
            return;
        }

        if (_offerKeys)
        {
            Dispatcher.UIThread.Post(OfferKeys, DispatcherPriority.Background);
        }
    }

    // why: asked for once the whole change is through, so the button is the opened card's and not the last one's
    private void OfferKeys()
    {
        if (!_offerKeys || _followed is not { } hub || RailAction(hub) is not { } button)
        {
            return;
        }

        var moved = Focused is { } now && !ReferenceEquals(now, _openedFrom);
        _offerKeys = !moved && !button.Focus(NavigationMethod.Tab);
    }

    // the button is off while the call runs, which drops the focus: a refused press gives it back
    private async Task PressRail(Button? button)
    {
        var had = button?.IsFocused == true;
        if (Hub is not { SelectedCard: { } card } hub)
        {
            return;
        }

        _pressedFrom[card.Id] = Focused;
        _personActed = false;
        await hub.PressRail(CancellationToken.None).ConfigureAwait(true);
        if (had && button is { IsEffectivelyVisible: true } && Focused is null)
        {
            _ = button.Focus(NavigationMethod.Tab);
        }
    }

    private IInputElement? Focused => TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();

    private Button? RailAction(BoardHubViewModel hub) =>
        hub.ShowRailBar && hub.ShowRailResume ? DetailRailResume
        : hub.ShowRailEmpty && hub.ShowRailButton ? DetailRailButton
        : null;
}
