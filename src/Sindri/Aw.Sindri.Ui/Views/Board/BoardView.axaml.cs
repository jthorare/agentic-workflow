using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>Work's board (boards spec PR 4 + Ph4b Clawban UI parity): left sidebar, stats strip + live filter, 5 color-accented columns with drag/drop + Move menu + inline quick-add, card actions, inline Peek pane, and right Card Detail Panel.</summary>
internal sealed partial class BoardView : UserControl
{
    private readonly DispatcherTimer _peekTick = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private BoardHubViewModel? _wiredHub;

    public BoardView()
    {
        InitializeComponent();
        _peekTick.Tick += (_, _) =>
        {
            Hub?.PeekTerminal.Tick();
            Hub?.DetailTerminal.Tick();
        };
        WireRunProgressTimer();
        WireTopLine();
        DataContextChanged += OnBoardDataContextChanged;
        DetachedFromVisualTree += (_, _) => _peekTick.Stop();
        SizeChanged += OnViewportSizeChanged;
        KeyDown += OnBoardKeyDown;
        AddHandler(KeyDownEvent, OnQuickAddKeyDown, RoutingStrategies.Tunnel);
        AddHandler(DragDrop.DragOverEvent, OnColumnDragOver);
        AddHandler(DragDrop.DropEvent, OnColumnDrop);
        AddHandler(PointerMovedEvent, OnBoardPointerMoved);
        AddHandler(PointerReleasedEvent, OnBoardPointerReleased, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(PointerCaptureLostEvent, OnBoardPointerCaptureLost);
        BoardPeekTerminal.WheelScrolled += (_, e) => _ = Hub?.ScrollPeekWheel(e.Lines, e.Column, e.Row);
    }

    private void OnBoardDataContextChanged(object? sender, EventArgs e)
    {
        if (_wiredHub is not null)
        {
            _wiredHub.DrawPeekFrame = null;
            _wiredHub.DrawDetailFrame = null;
            _wiredHub.RevealCard = null;
            _wiredHub.PropertyChanged -= OnHubPropertyChanged;
        }

        _wiredHub = Hub;
        if (_wiredHub is not null)
        {
            _wiredHub.DrawPeekFrame = grid => BoardPeekTerminal.PaneDrawing.Draw(grid);
            _wiredHub.DrawDetailFrame = grid => BoardCardDetail.ChatTerminal.PaneDrawing.Draw(grid);
            _wiredHub.RevealCard = ShowNewCard;
            _wiredHub.PropertyChanged += OnHubPropertyChanged;
            _peekTick.IsEnabled = _wiredHub.HasPeek || _wiredHub.HasDetailChat;
        }
        else
        {
            _peekTick.Stop();
        }
    }

    private void OnHubPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        RefitTopLine(e.PropertyName);
        if (string.Equals(e.PropertyName, nameof(BoardHubViewModel.HasPeek), StringComparison.Ordinal)
            || string.Equals(e.PropertyName, nameof(BoardHubViewModel.HasDetailChat), StringComparison.Ordinal))
        {
            _peekTick.IsEnabled = Hub?.HasPeek == true || Hub?.HasDetailChat == true;
        }
    }

    private BoardHubViewModel? Hub => DataContext as BoardHubViewModel;

    private static BoardCardViewModel? Card(object? sender) => sender is StyledElement { DataContext: BoardCardViewModel card } ? card : null;

    private static BoardColumnViewModel? Column(object? sender) => sender is StyledElement { DataContext: BoardColumnViewModel column } ? column : null;

    private void OnViewportSizeChanged(object? sender, SizeChangedEventArgs e) => Hub?.UpdateViewportWidth(e.NewSize.Width);

    private void OnBoardKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Hub?.HandleEscape(CardAt(e.Source)) == true)
        {
            e.Handled = true;
        }
    }

    private void OnBeginAddBoard(object? sender, RoutedEventArgs e)
    {
        Hub?.BeginAddBoard();
        _ = BoardNewNameBox.Focus();
    }

    private void OnCancelAddBoard(object? sender, RoutedEventArgs e)
    {
        Hub?.CancelAddBoard();
        _ = BoardAddButton.Focus();
    }

    private void OnSidebarAgent(object? sender, RoutedEventArgs e)
    {
        if (sender is StyledElement { DataContext: BoardAgentEntry entry })
        {
            Hub?.SelectAgentEntry(entry);
        }
    }

    private void OnToggleColumnCollapse(object? sender, RoutedEventArgs e) => Column(sender)?.ToggleCollapsed();

    private void OnBeginAddCard(object? sender, RoutedEventArgs e)
    {
        Column(sender)?.BeginAddCard();
        // why: the button hides with the focus on it, and letters typed on the page are the app's shortcuts
        var box = (sender as Visual)?.GetVisualParent()?.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(static t => string.Equals(t.Name, "BoardAddCardBox", StringComparison.Ordinal));
        _ = box?.Focus();
    }

    private void OnPeekCard(object? sender, RoutedEventArgs e) => Card(sender)?.Peek();

    private void OnClosePeek(object? sender, RoutedEventArgs e) => Hub?.ClosePeek();

    private void OnCardPressed(object? sender, PointerPressedEventArgs e)
    {
        // why: a press in the card's menu or flyout reaches the card too; only one drawn inside the card opens it
        if (sender is not Visual host || e.Source is not Control source || (source != host && !host.IsVisualAncestorOf(source))
            || source.FindAncestorOfType<Button>() is not null || Card(sender) is not { } card)
        {
            return;
        }

        card.Select();
        if (card.IsDraggable && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            (_dragCandidate, _dragStart, _dragPressed) = (card, e.GetPosition(this), e);
        }
    }

    private void OnCardKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && e.Source is Border && Card(sender) is { } card)
        {
            card.Select();
            e.Handled = true;
        }
    }

    private void OnMoveMenuClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button || Card(sender) is not { IsDraggable: true } card || Hub is not { } hub)
        {
            return;
        }

        var menu = new ContextMenu();
        foreach (var col in hub.AvailableColumns.Where(c => !string.Equals(c, card.Column, StringComparison.OrdinalIgnoreCase)))
        {
            var target = col;
            var item = new MenuItem { Header = target };
            item.Click += (_, _) => _ = card.MoveTo(target, CancellationToken.None);
            _ = menu.Items.Add(item);
        }

        menu.Open(button);
    }

#pragma warning disable MA0155 // why: an Avalonia RoutedEvent handler returns void, so it can only be async void
    private async void OnToggleSettings(object? sender, RoutedEventArgs e)
    {
        if (Hub is not { } hub)
        {
            return;
        }

        await hub.ToggleSettingsAsync(CancellationToken.None).ConfigureAwait(true);
        if (sender is MenuItem item)
        {
            item.SetCurrentValue(MenuItem.IsCheckedProperty, hub.IsSettingsOpen);
        }
    }

    private async void OnSidebarBoard(object? sender, RoutedEventArgs e)
    {
        if (sender is StyledElement { DataContext: BoardChoice choice } && Hub is { } hub)
        {
            await hub.Pick(choice.Id, CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnSubmitAddBoard(object? sender, RoutedEventArgs e)
    {
        if (Hub is { } hub)
        {
            await hub.SubmitAddBoard(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnSyncLinear(object? sender, RoutedEventArgs e)
    {
        if (Hub is { } hub)
        {
            await hub.SyncLinear(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnMakeRexWall(object? sender, RoutedEventArgs e)
    {
        if (Hub is { } hub)
        {
            _ = await hub.MakeRexWallAsync(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnRestoreRexWall(object? sender, RoutedEventArgs e)
    {
        if (Hub is { } hub)
        {
            _ = await hub.RestoreRexWallAsync(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnNewBoardKey(object? sender, KeyEventArgs e)
    {
        if (Hub is not { } hub)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            await hub.SubmitAddBoard(CancellationToken.None).ConfigureAwait(true);
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            hub.CancelAddBoard();
        }
    }

    private async void OnAddAndStart(object? sender, RoutedEventArgs e)
    {
        if (Column(sender) is { } col && Hub is { } hub)
        {
            await hub.AddAndStartCard(col, CancellationToken.None).ConfigureAwait(true);
        }
    }

    private void OnQuickAddKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Source is not TextBox box || !box.Classes.Contains("board-quick-add") || Column(box) is not { } col || Hub is not { } hub)
        {
            return;
        }

        if (e.Key == Key.Enter && !e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            e.Handled = true;
            var start = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != KeyModifiers.None;
            _ = start ? hub.AddAndStartCard(col, CancellationToken.None) : hub.SubmitAddCard(col, CancellationToken.None);
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            col.CancelAddCard();
        }
    }

    private async void OnRetry(object? sender, RoutedEventArgs e)
    {
        if (Hub is { } board)
        {
            await board.Retry(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnOpenInRex(object? sender, RoutedEventArgs e)
    {
        if (Card(sender) is { } card)
        {
            await card.OpenInRex(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnOpenLink(object? sender, RoutedEventArgs e)
    {
        if (Card(sender) is { } card)
        {
            _ = await card.OpenLink(CancellationToken.None).ConfigureAwait(true);
        }
    }
#pragma warning restore MA0155
}
