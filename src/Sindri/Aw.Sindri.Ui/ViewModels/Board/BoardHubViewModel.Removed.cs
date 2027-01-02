using System.Collections.ObjectModel;
using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Remove from board, Undo and the removed cards' list (<see cref="BoardHubViewModel"/>, continued).</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>The cards removed from the drawn board, newest change first.</summary>
    public ObservableCollection<BoardRemovedCard> RemovedCards { get; } = [];

    /// <summary>True when the board has removed cards to list.</summary>
    public bool HasRemovedCards => RemovedCards.Count > 0;

    /// <summary>The toggle's words: "Removed (N)".</summary>
    public string RemovedText => Labels.BoardRemovedCount(RemovedCards.Count);

    /// <summary>True while the removed cards' list is open.</summary>
    public bool ShowsRemovedCards { get; private set => Set(ref field, value); }

    /// <summary>The card just removed, which Undo restores; null when there is none.</summary>
    public BoardRemovedCard? JustRemoved
    {
        get;
        private set
        {
            Set(ref field, value);
            Changed(nameof(HasUndo), nameof(UndoText));
        }
    }

    /// <summary>True when Undo is offered.</summary>
    public bool HasUndo => JustRemoved is not null;

    /// <summary>The Undo button's text.</summary>
    public string UndoLabel { get; } = Labels.BoardUndo;

    /// <summary>What Undo would bring back.</summary>
    public string UndoText => JustRemoved is { } card ? Labels.BoardRemovedUndo(card.Title) : string.Empty;

    /// <summary>Why the last restore was refused; empty when it wasn't.</summary>
    public string RemovedFailedText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Opens or closes the removed cards' list.</summary>
    internal void ToggleRemovedCards() => ShowsRemovedCards = !ShowsRemovedCards;

    /// <summary>Restores a removed card and reads the board again.</summary>
    /// <param name="card">The removed card.</param>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <returns>A task that completes once the board is read again, or the refusal is shown.</returns>
    internal async Task RestoreCardAsync(BoardRemovedCard card, CancellationToken cancellationToken)
    {
        if (_url is not { } url)
        {
            return;
        }

        RemovedFailedText = string.Empty;
        var restored = await _api.SetBoardCardArchived(url, card.Id, archived: false, card.Version > 0 ? card.Version : null, cancellationToken).ConfigureAwait(true);
        if (restored.IsError)
        {
            RemovedFailedText = Labels.BoardActionFailed("restore the card", restored.Error);
        }
        else if (string.Equals(JustRemoved?.Id, card.Id, StringComparison.Ordinal))
        {
            JustRemoved = null;
        }

        await Refresh(url, cancellationToken).ConfigureAwait(true);
    }

    private async Task<Error?> RemoveCardAsync(BoardCardViewModel card, CancellationToken cancellationToken)
    {
        if (_url is not { } url || !card.IsDraggable || card.IsPrOnly)
        {
            return null;
        }

        var removed = await _api.SetBoardCardArchived(url, card.Id, archived: true, card.Version > 0 ? card.Version : null, cancellationToken).ConfigureAwait(true);
        if (removed.IsError)
        {
            return removed.Error;
        }

        RemovedFailedText = string.Empty;
        JustRemoved = new BoardRemovedCard(card.Id, card.Title, card.Column, removed.Value.Card?.Version ?? 0);
        await Refresh(url, cancellationToken).ConfigureAwait(true);
        return null;
    }

    private void ShowRemoved(IReadOnlyList<BoardCardRowView>? removed)
    {
        Patch.To(RemovedCards, [.. (removed ?? []).Select(static c => new BoardRemovedCard(c.Id, BoardText.Clean(c.Title), c.Column, c.Version))]);
        ShowsRemovedCards &= HasRemovedCards;
        Changed(nameof(HasRemovedCards), nameof(RemovedText));
    }

    // another board, or none: its removed cards and its Undo don't carry over
    private void ClearRemoved()
    {
        JustRemoved = null;
        RemovedFailedText = string.Empty;
        ShowRemoved(removed: null);
        ClearFinished();
    }
}
