using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>Pointer drag-and-drop between columns (<see cref="BoardView"/>, continued).</summary>
internal sealed partial class BoardView
{
    private const string DragCardFormat = "aw.sindri.board.card";

    private Point? _dragStart;
    private BoardCardViewModel? _dragCandidate;
    private PointerPressedEventArgs? _dragPressed;

    private void OnBoardPointerReleased(object? sender, PointerReleasedEventArgs e) => ClearDragCandidate();

    private void OnBoardPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e) => ClearDragCandidate();

    private void ClearDragCandidate() => (_dragCandidate, _dragStart, _dragPressed) = (null, null, null);

    private void OnColumnDragOver(object? sender, DragEventArgs e) =>
        e.DragEffects = e.DataTransfer.Contains(DataFormat.Text) ? DragDropEffects.Move : DragDropEffects.None;

    private void OnBoardPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragCandidate is not { } card || _dragStart is not { } start || _dragPressed is not { } pressed)
        {
            return;
        }

        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            ClearDragCandidate();
            return;
        }

        var pos = e.GetPosition(this);
        if (Math.Abs(pos.X - start.X) < 8 && Math.Abs(pos.Y - start.Y) < 8)
        {
            return;
        }

        ClearDragCandidate();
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
}
