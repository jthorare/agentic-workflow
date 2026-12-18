using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>Work's board (boards spec PR 4 + Ph4b Clawban UI parity): left sidebar, stats strip + live filter, 5 color-accented columns with drag/drop + Move menu + inline quick-add, card actions, inline Peek pane, and right Card Detail Panel.</summary>
internal sealed partial class BoardView : UserControl
{
    private const string DragCardFormat = "aw.sindri.board.card";

    private Point? _dragStart;
    private BoardCardViewModel? _dragCandidate;
    private PointerPressedEventArgs? _dragPressed;

    public BoardView()
    {
        InitializeComponent();
        SizeChanged += OnViewportSizeChanged;
        KeyDown += OnBoardKeyDown;
        AddHandler(DragDrop.DragOverEvent, OnColumnDragOver);
        AddHandler(DragDrop.DropEvent, OnColumnDrop);
        AddHandler(PointerMovedEvent, OnBoardPointerMoved);
        AddHandler(PointerReleasedEvent, OnBoardPointerReleased);
    }

    private BoardHubViewModel? Hub => DataContext as BoardHubViewModel;

    private static BoardCardViewModel? Card(object? sender) => sender is StyledElement { DataContext: BoardCardViewModel card } ? card : null;

    private static BoardColumnViewModel? Column(object? sender) => sender is StyledElement { DataContext: BoardColumnViewModel column } ? column : null;

    private void OnViewportSizeChanged(object? sender, SizeChangedEventArgs e) => Hub?.UpdateViewportWidth(e.NewSize.Width);

    private void OnBoardKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Hub?.HandleEscape() == true)
        {
            e.Handled = true;
        }
    }

    // A toggle flips itself on a click; the filter shown is the view model's.
    private void OnRadar(object? sender, RoutedEventArgs e)
    {
        if (Hub is not { } board)
        {
            return;
        }

        board.ToggleRadar();
        if (sender is ToggleButton pill)
        {
            pill.SetCurrentValue(ToggleButton.IsCheckedProperty, board.IsRadarOn);
        }
    }

    private void OnConnect(object? sender, RoutedEventArgs e) => Hub?.RequestConnect();

    private void OnNeedsYou(object? sender, RoutedEventArgs e) => Hub?.JumpToFirstNeedsYou();

    private void OnBeginAddBoard(object? sender, RoutedEventArgs e) => Hub?.BeginAddBoard();

    private void OnCancelAddBoard(object? sender, RoutedEventArgs e) => Hub?.CancelAddBoard();

    private void OnSidebarAgent(object? sender, RoutedEventArgs e)
    {
        if (sender is StyledElement { DataContext: BoardAgentEntry entry })
        {
            Hub?.SelectAgentEntry(entry);
        }
    }

    private void OnToggleColumnCollapse(object? sender, RoutedEventArgs e) => Column(sender)?.ToggleCollapsed();

    private void OnBeginAddCard(object? sender, RoutedEventArgs e) => Column(sender)?.BeginAddCard();

    private void OnPeekCard(object? sender, RoutedEventArgs e) => Card(sender)?.Peek();

    private void OnClosePeek(object? sender, RoutedEventArgs e) => Hub?.ClosePeek();

    private void OnCardPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source is Control source && source.FindAncestorOfType<Button>() is not null)
        {
            return;
        }

        if (Card(sender) is not { } card)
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

    private void OnBoardPointerReleased(object? sender, PointerReleasedEventArgs e) => (_dragCandidate, _dragStart, _dragPressed) = (null, null, null);

    private void OnColumnDragOver(object? sender, DragEventArgs e) =>
        e.DragEffects = e.DataTransfer.Contains(DataFormat.Text) ? DragDropEffects.Move : DragDropEffects.None;

    private void OnBoardPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragCandidate is not { } card || _dragStart is not { } start || _dragPressed is not { } pressed)
        {
            return;
        }

        var pos = e.GetPosition(this);
        if (Math.Abs(pos.X - start.X) < 8 && Math.Abs(pos.Y - start.Y) < 8)
        {
            return;
        }

        (_dragCandidate, _dragStart, _dragPressed) = (null, null, null);
        _ = StartDragAsync(pressed, card);
    }

    private void OnColumnDrop(object? sender, DragEventArgs e) => _ = HandleDropAsync(e);

    private static async Task StartDragAsync(PointerPressedEventArgs pressed, BoardCardViewModel card)
    {
        using var transfer = new DataTransfer();
        transfer.Add(DataTransferItem.CreateText(DragCardFormat + ":" + card.Id));
        _ = await DragDrop.DoDragDropAsync(pressed, transfer, DragDropEffects.Move).ConfigureAwait(true);
    }

    private async Task HandleDropAsync(DragEventArgs e)
    {
        if (Hub is not { } hub || e.Source is not Control control)
        {
            return;
        }

        var columnBorder = control.FindAncestorOfType<Border>(includeSelf: true);
        while (columnBorder is not null && columnBorder.DataContext is not BoardColumnViewModel)
        {
            columnBorder = columnBorder.FindAncestorOfType<Border>();
        }

        if (columnBorder?.DataContext is not BoardColumnViewModel targetColumn)
        {
            return;
        }

        var text = e.DataTransfer.TryGetText();
        if (text is null || !text.StartsWith(DragCardFormat + ":", StringComparison.Ordinal))
        {
            return;
        }

        var cardId = text[(DragCardFormat.Length + 1)..];
        var card = hub.Columns.SelectMany(static c => c.All).FirstOrDefault(c => string.Equals(c.Id, cardId, StringComparison.Ordinal));
        if (card is { IsDraggable: true })
        {
            await card.MoveTo(targetColumn.Key, CancellationToken.None).ConfigureAwait(true);
        }
    }

#pragma warning disable MA0155 // why: an Avalonia RoutedEvent handler returns void, so it can only be async void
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

    private async void OnQuickAddKeyDown(object? sender, KeyEventArgs e)
    {
        if (Column(sender) is not { } col || Hub is not { } hub)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            await hub.SubmitAddCard(col, CancellationToken.None).ConfigureAwait(true);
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

    private async void OnStartCard(object? sender, RoutedEventArgs e)
    {
        if (Card(sender) is { } card)
        {
            await card.Start(CancellationToken.None).ConfigureAwait(true);
        }
    }
#pragma warning restore MA0155
}
