using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Agents;
using Aw.Sindri.Ui.Views.Terminal;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>The right Card Detail &amp; Live Chat side rail (Clawban parity): live interactive terminal chat + waiting prompt banner, editable Title, Status, Priority, Due, Labels, Hands-off switch, Notes, and Agent · Rex section.</summary>
internal sealed partial class BoardCardDetailPanel : UserControl
{
    private readonly TerminalTyping _typing;

    public BoardCardDetailPanel()
    {
        InitializeComponent();
        _typing = new TerminalTyping(DetailChatTerminal, DispatchChatKey);
        OpenDetailsAtTheirTop();
        KeepPrFocus();
        DataContextChanged += (_, _) => FollowRail();
        DetailChatTerminal.FitChanged += (_, e) => _ = Hub?.FitDetailPane(e.Columns, e.Rows);
        DetailChatTerminal.AttentionChanged += (_, e) => _ = Hub?.AttendDetailPane(e.Attention);
        DetailChatTerminal.WheelScrolled += (_, e) => _ = Hub?.ScrollDetailWheel(e.Lines, e.Column, e.Row);
        DetailChatTerminal.AddHandler(PointerPressedEvent, (_, _) => _ = DetailChatTerminal.Focus(NavigationMethod.Pointer), RoutingStrategies.Tunnel, handledEventsToo: true);
        DetailChatTerminal.AddHandler(KeyDownEvent, OnChatKeyDown, RoutingStrategies.Tunnel);
        KeepTerminalKeys(DetailRunStepsToggle);
    }

    private void OnRail(object? sender, RoutedEventArgs e) => _ = PressRail(sender as Button);

    private void OnSendReply(object? sender, RoutedEventArgs e) => _ = Hub?.SendReply(CancellationToken.None);

    private void OnChooseReply(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: CardReplyChoice choice })
        {
            _ = Hub?.ChooseReply(choice, CancellationToken.None);
        }
    }

    private void OnLinkIssue(object? sender, RoutedEventArgs e) => _ = Hub?.LinkIssue(CancellationToken.None);

    private void OnReleaseReply(object? sender, RoutedEventArgs e) => _ = Hub?.ReleaseReply(CancellationToken.None);

    private void OnTakeBackReply(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: CardReplyWaitingRow row })
        {
            _ = Hub?.TakeBackReply(row, CancellationToken.None);
        }
    }

    private void OnReplyKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            _ = Hub?.SendReply(CancellationToken.None);
        }
    }

    private void OnChatKeyDown(object? sender, KeyEventArgs e)
    {
        if (Hub is not { ShowDetailChat: true } hub || IsNotForTheTerminal(hub, e))
        {
            return;
        }

        var name = TerminalKeyNames.From(e.Key, e.KeyModifiers);
        if (PastesAfterTheEnd(hub, name))
        {
            e.Handled = true;
            return;
        }

        if (hub.ShowRailBar && string.Equals(name, "Enter", StringComparison.Ordinal))
        {
            e.Handled = true;
            _ = hub.PressRail(CancellationToken.None);
            return;
        }

        switch (hub.DetailTerminal.Route(name))
        {
            case TerminalKeyRoute.Handled:
                e.Handled = true;
                break;
            case TerminalKeyRoute.Pane:
                _typing.Take(e, name);
                break;
            case TerminalKeyRoute.Page:
            default:
                e.Handled = IsTypedForTheAgent(hub, e);
                break;
        }
    }

    // why: an ended terminal gives its keys to the page, so no paste would reach it
    private static bool PastesAfterTheEnd(BoardHubViewModel hub, string name) =>
        (TerminalKeyNames.IsPaste(name) || TerminalKeyNames.IsPictureKey(name)) && hub.DetailTerminal.SayNoAgent();

    // why: until the agent is attached there is nothing to type to: a button inside the pane keeps its own keys, and Tab and Esc leave
    private static bool IsNotForTheTerminal(BoardHubViewModel hub, KeyEventArgs e) =>
        hub.DetailTerminal.State != TerminalState.Attached && (e.Source is Button || (hub.DetailTerminal.IsPaneAccented && e.Key is Key.Tab or Key.Escape));

    // why: a letter typed into a terminal that takes no typing yet goes nowhere, never to the app's shortcuts. Tab, Esc, F6 and chords still leave
    private static bool IsTypedForTheAgent(BoardHubViewModel hub, KeyEventArgs e) =>
        hub.DetailTerminal.State != TerminalState.Attached && e.Key is not (Key.Tab or Key.Escape or Key.F6)
        && (e.KeyModifiers & ~KeyModifiers.Shift) == KeyModifiers.None;

    private void DispatchChatKey(string name, string? symbol)
    {
        if (Hub is not { } hub)
        {
            return;
        }

        if (string.Equals(name, "Shift+PageUp", StringComparison.Ordinal))
        {
            _ = hub.ScrollDetail(1);
            return;
        }

        if (string.Equals(name, "Shift+PageDown", StringComparison.Ordinal))
        {
            _ = hub.ScrollDetail(-1);
            return;
        }

        _ = TerminalKeyNames.IsPaste(name) ? PasteIntoChatAsync(hub)
            : TerminalKeyNames.IsPictureKey(name) ? AttachOrKeyAsync(hub, name, symbol)
            : hub.SendDetailKey(name, symbol);
    }

    private async Task AttachOrKeyAsync(BoardHubViewModel hub, string name, string? symbol)
    {
        var version = hub.DetailTerminal.TargetVersion;
        if (!await TerminalFiles.TryAttach(hub.DetailTerminal, TopLevel.GetTopLevel(this)?.Clipboard).ConfigureAwait(true) && hub.DetailTerminal.TargetVersion == version)
        {
            _ = await hub.SendDetailKey(name, symbol).ConfigureAwait(true);
        }
    }

    private async Task PasteIntoChatAsync(BoardHubViewModel hub)
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
        {
            return;
        }

        if (await TerminalFiles.TryAttach(hub.DetailTerminal, clipboard).ConfigureAwait(true))
        {
            return;
        }

        string? text;
        try
        {
            text = await clipboard.TryGetTextAsync().ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is TimeoutException or System.Runtime.InteropServices.ExternalException or IOException or InvalidOperationException or ObjectDisposedException or OperationCanceledException)
        {
            return;
        }

        if (!string.IsNullOrEmpty(text))
        {
            _ = await hub.SendDetailPaste(text).ConfigureAwait(true);
        }
    }

    /// <summary>The embedded live agent chat terminal inside the side rail.</summary>
    internal EmbeddedTerminalPane ChatTerminal => DetailChatTerminal;

    /// <summary>The panel's quick action button, which takes the focus back when its question goes.</summary>
    internal Button AdvanceButton => DetailQuickActionButton;

    private BoardHubViewModel? Hub => DataContext as BoardHubViewModel;

    private BoardCardViewModel? CurrentCard => Hub?.SelectedCard;

    private void OnClose(object? sender, RoutedEventArgs e) => Hub?.CloseDetail();

    private void OnShowChat(object? sender, RoutedEventArgs e) => Hub?.ShowDetailChatTab();

    private void OnShowDetails(object? sender, RoutedEventArgs e) => Hub?.ShowDetailPropertiesTab();

    private void OnPeek(object? sender, RoutedEventArgs e) => CurrentCard?.Peek();

    private void OnToggleRunSteps(object? sender, RoutedEventArgs e) => CurrentCard?.ToggleSteps();

    private void OnOpenWorkflowRun(object? sender, RoutedEventArgs e) => CurrentCard?.OpenWorkflowRun();

    private void OnQuickActionMenu(object? sender, RoutedEventArgs e)
    {
        if (sender is Button button && CurrentCard is { IsDraggable: true } card)
        {
            BoardView.OpenQuickActionMenu(button, card);
        }
    }

#pragma warning disable MA0155 // why: an Avalonia RoutedEvent handler returns void, so it can only be async void
    private async void OnStatusChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox { SelectedItem: string target } combo && CurrentCard is { } card && !string.Equals(card.Column, target, StringComparison.OrdinalIgnoreCase))
        {
            await card.MoveTo(target, CancellationToken.None).ConfigureAwait(true);
            if (ReferenceEquals(CurrentCard, card))
            {
                combo.SetCurrentValue(Avalonia.Controls.Primitives.SelectingItemsControl.SelectedItemProperty, card.Column);
            }
        }
    }

    private void OnDetailEdited(object? sender, RoutedEventArgs e) => SaveDetails();

    private void OnTitleKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            SaveDetails();
        }
        else if (e.Key == Key.Escape && CurrentCard is { HasTypedTitle: true } card)
        { // why: Escape would close the panel, and closing saves what is in the box
            e.Handled = true;
            card.RestoreTitle();
        }
    }

    private void OnPriorityChanged(object? sender, SelectionChangedEventArgs e) => SaveDetails();

    private void SaveDetails()
    {
        if (CurrentCard is { } card)
        {
            _ = Hub?.SaveDetails(card, CancellationToken.None);
        }
    }

    private async void OnHandsOffChanged(object? sender, RoutedEventArgs e)
    {
        if (sender is ToggleSwitch toggle && CurrentCard is { } card)
        {
            var desired = toggle.IsChecked == true;
            if (card.IsHandsOff != desired)
            {
                await card.SetHandsOff(desired, CancellationToken.None).ConfigureAwait(true);
                if (ReferenceEquals(CurrentCard, card))
                {
                    toggle.SetCurrentValue(Avalonia.Controls.Primitives.ToggleButton.IsCheckedProperty, card.IsHandsOff);
                }
            }
        }
    }

    private async void OnOpenInRex(object? sender, RoutedEventArgs e)
    {
        if (CurrentCard is { } card)
        {
            await card.OpenInRex(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnOpenLink(object? sender, RoutedEventArgs e)
    {
        if (CurrentCard is { } card)
        {
            _ = await card.OpenLink(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnOpenIssue(object? sender, RoutedEventArgs e)
    {
        if (CurrentCard is { } card)
        {
            _ = await card.OpenIssue(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnRunAgain(object? sender, RoutedEventArgs e)
    {
        if (CurrentCard is { } card)
        {
            await card.RerunFailedStep(carryOn: false, CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnContinueStep(object? sender, RoutedEventArgs e)
    {
        if (CurrentCard is { } card)
        {
            await card.RerunFailedStep(carryOn: true, CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnQuickActionPrimary(object? sender, RoutedEventArgs e)
    {
        if (CurrentCard is { } card)
        {
            await card.RunPrimaryQuickActionAsync(CancellationToken.None).ConfigureAwait(true);
        }
    }
#pragma warning restore MA0155
}
