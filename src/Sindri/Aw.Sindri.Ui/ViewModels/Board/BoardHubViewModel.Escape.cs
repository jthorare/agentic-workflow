namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>What Escape closes on the board, one thing per press (<see cref="BoardHubViewModel"/>, continued).</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>Handles Escape on the board: answers the question of the card at hand with no, else closes Peek, Detail Panel, Settings Panel, or inline add forms.</summary>
    /// <param name="focused">The card that holds the focus; null when none does.</param>
    /// <returns>True when Escape closed something on the board.</returns>
    internal bool HandleEscape(BoardCardViewModel? focused = null)
    {
        ForgetMenuAddCard();
        if ((Asking(focused) ?? Asking(SelectedCard)) is { } asking) { asking.KeepColumn(); return true; }
        if (HasPeek) { ClosePeek(); return true; }
        if (HasSelectedCard) { CloseDetail(); return true; }
        if (IsSettingsOpen) { CloseSettings(); return true; }
        if (IsAddingBoard) { CancelAddBoard(); return true; }
        if (Columns.FirstOrDefault(static c => c.IsAddingCard) is { } adding) { adding.CancelAddCard(); return true; }
        return false;
    }

    // why: the question of any other card may be out of sight, so Escape never answers it
    private static BoardCardViewModel? Asking(BoardCardViewModel? card) => card is { IsAskingAdvance: true } ? card : null;
}
