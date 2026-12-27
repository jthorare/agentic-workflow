using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>Where the keys go in the side rail (<see cref="BoardCardDetailPanel"/>, continued; issue 6774): to Start or Resume when a card is opened, to the terminal once the agent is back.</summary>
internal sealed partial class BoardCardDetailPanel
{
    private BoardHubViewModel? _followed;
    private bool _offerKeys;
    private IInputElement? _openedFrom;
    private readonly Dictionary<string, IInputElement?> _pressedFrom = new(StringComparer.Ordinal);
    private TopLevel? _watched;
    private IInputElement? _lastOutside;   // the last element outside the terminal that had the keys
    private (string? Card, IInputElement? Keys) _atPress;

    /// <inheritdoc/>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _watched = TopLevel.GetTopLevel(this);
        _watched?.AddHandler(GotFocusEvent, OnFocusMoved, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _watched?.RemoveHandler(GotFocusEvent, OnFocusMoved);
        _watched = null;
    }

    // why: a click moves the focus off the terminal, and the next letters would be the app's shortcuts. A button pressed from the keyboard keeps it
    private void KeepTerminalKeys(Control control)
    {
        var held = false;
        control.AddHandler(PointerPressedEvent, (_, _) => held = DetailChatTerminal.IsKeyboardFocusWithin, RoutingStrategies.Tunnel, handledEventsToo: true);
        control.AddHandler(PointerReleasedEvent, (_, _) =>
        {
            if (held)
            {
                _ = DetailChatTerminal.Focus(NavigationMethod.Pointer);
            }
        }, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    private void OnFocusMoved(object? sender, RoutedEventArgs e)
    {
        if (e.Source is IInputElement held && !ReferenceEquals(held, DetailChatTerminal))
        {
            _lastOutside = held;
        }
    }

    private void FollowRail()
    {
        if (_followed is { } old)
        {
            old.RailTakesKeys -= OnRailTakesKeys;
            old.RailPressed -= OnRailPressed;
            old.RailRefused -= OnRailRefused;
            old.KeysAsked -= OnKeysAsked;
            old.PropertyChanged -= OnHubChanged;
        }

        _followed = Hub;
        if (_followed is { } hub)
        {
            hub.RailTakesKeys += OnRailTakesKeys;
            hub.RailPressed += OnRailPressed;
            hub.RailRefused += OnRailRefused;
            hub.KeysAsked += OnKeysAsked;
            hub.PropertyChanged += OnHubChanged;
        }

        FollowRunBoxes();
        OnKeysAsked(this, EventArgs.Empty);   // a link may have opened the card before this panel was there
    }

    // the terminal shows only after this layout pass, so the focus is asked for once it did
    private void OnRailTakesKeys(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(TakeKeys, DispatcherPriority.Background);

    private void OnKeysAsked(object? sender, EventArgs e) => Dispatcher.UIThread.Post(TakeLinkedKeys, DispatcherPriority.Background);

    // a link asked for this card's terminal; it stays asked until the terminal can take the focus
    private void TakeLinkedKeys()
    {
        if (_followed is { KeysFor: { } card } hub && string.Equals(hub.SelectedCard?.Id, card, StringComparison.Ordinal) && DetailChatTerminal.Focus(NavigationMethod.Tab))
        {
            hub.KeysTaken();
        }
    }

    // why: from the press on the keys must not be on the page, where the next letters are the app's shortcuts. The button goes off with the call, so
    // the terminal takes them at once, before it has anything to type into
    private void OnRailPressed(object? sender, EventArgs e)
    {
        // why: a pressed button is off by now and holds nothing, so the last holder counts; a press made from the terminal stays in it
        _atPress = (Hub?.SelectedCard?.Id, DetailChatTerminal.IsFocused ? null : _lastOutside);
        _ = DetailChatTerminal.Focus(NavigationMethod.Tab);
    }

    // why: the empty terminal's panel covers it, so keys left there show nowhere: they go back once the button is on again
    private void OnRailRefused(object? sender, EventArgs e) => Dispatcher.UIThread.Post(GiveKeysBack, DispatcherPriority.Background);

    private void GiveKeysBack()
    {
        if (DetailChatTerminal.IsFocused && string.Equals(Hub?.SelectedCard?.Id, _atPress.Card, StringComparison.Ordinal)
            && _atPress.Keys is InputElement { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } held)
        {
            _ = held.Focus(NavigationMethod.Tab);
        }
    }

    // why: only while the keys are where they were at the press, or nowhere: a person who types elsewhere by now keeps typing there
    private void TakeKeys()
    {
        // a Start on the column card opened the card with the keys still on that button
        var pressed = Hub?.SelectedCard is { } card ? _pressedFrom.GetValueOrDefault(card.Id) : null;
        if (Focused is not { } now || ReferenceEquals(now, pressed) || ReferenceEquals(now, _openedFrom))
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
            FollowRunBoxes();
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
        await hub.PressRail(CancellationToken.None).ConfigureAwait(true);
        if (had && button is { IsEffectivelyVisible: true } && (Focused is null || DetailChatTerminal.IsFocused))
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
