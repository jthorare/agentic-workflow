namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>A pull request the card is linked to while the served board holds no live state for it (<see cref="BoardCardViewModel"/>, continued): it merged, it was closed, or Sindri has no record of it.</summary>
internal sealed partial class BoardCardViewModel
{
    // what became of the bound pull request once it is no longer open; null when it is open or not known
    private bool? _prMerged;

    /// <summary>True when the card draws a PR: an open one with its state, or a linked one Sindri has no state for.</summary>
    public bool ShowsPr => HasPr || PrimaryPr.Length > 0;

    /// <summary>True only when a stored record says that the card's pull request merged. One that left the open list may also be closed, or not read.</summary>
    internal bool IsPrMerged => ShowsPr && !HasPr && _prMerged == true;

    /// <summary>True when a stored record says that the card's pull request was closed without a merge.</summary>
    internal bool IsPrClosed => ShowsPr && !HasPr && _prMerged == false;

    /// <summary>True when nobody can say what became of the card's pull request.</summary>
    internal bool IsMergeNotKnown => ShowsPr && !HasPr && _prMerged is null;

    /// <summary>"PR closed, not merged", or "PR state unknown" for a linked PR with no state; empty otherwise, and unknown on a done card, whose "Merged" step says it.</summary>
    public string PrStateNote =>
        IsPrClosed ? Labels.BoardPrClosed
        : IsMergeNotKnown && !IsDoneColumn ? Labels.BoardPrStateUnknown
        : string.Empty;

    /// <summary>Why a card with a linked pull request has no Merge button; empty when nothing is to say.</summary>
    public string MergeUnreadNote =>
        IsMergeNotKnown && !IsDoneColumn && !string.Equals(PrimaryPr, _mergedPull, StringComparison.OrdinalIgnoreCase) ? Labels.BoardMergeUnread : string.Empty;

    // the reason of the "Merged" step with no answer, for the card's accessible name
    private string MergeNote => IsMergeNotKnown ? Labels.BoardMergeNotKnown : string.Empty;

    /// <summary>True when <see cref="MergeUnreadNote"/> says something.</summary>
    public bool HasMergeUnreadNote => MergeUnreadNote.Length > 0;

    private string MergedStatusLine => IsPrMerged ? $"Merged · PR {PrNumberText}" : string.Empty;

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
