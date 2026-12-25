namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>A pull request the card is linked to while the served board holds no state for it (<see cref="BoardCardViewModel"/>, continued): Sindri reads no pull requests of the repo, or this one is no longer open.</summary>
internal sealed partial class BoardCardViewModel
{
    /// <summary>True when the card draws a PR: an open one with its state, or a linked one Sindri has no state for.</summary>
    public bool ShowsPr => HasPr || PrimaryPr.Length > 0;

    /// <summary>"PR state unknown" for a linked PR with no state; empty otherwise, and on a done card, which already reads as merged.</summary>
    public string PrStateNote => ShowsPr && !HasPr && !IsDoneColumn ? Labels.BoardPrStateUnknown : string.Empty;

    /// <summary>True when there is a note about the PR's state.</summary>
    public bool HasPrStateNote => PrStateNote.Length > 0;

    private void AddPrStateNote(List<BoardChip> chips)
    {
        if (HasPrStateNote)
        {
            chips.Add(new BoardChip(PrStateNote, BoardTone.Neutral));
        }
    }
}
