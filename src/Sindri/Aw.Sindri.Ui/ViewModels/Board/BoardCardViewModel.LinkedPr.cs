namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>A pull request the card is linked to while the served board holds no state for it (<see cref="BoardCardViewModel"/>, continued): Sindri reads no pull requests of the repo, or this one is no longer open.</summary>
internal sealed partial class BoardCardViewModel
{
    private string? _readRepo;

    /// <summary>True when the card draws a PR: an open one with its state, or a linked one Sindri has no state for.</summary>
    public bool ShowsPr => HasPr || PrimaryPr.Length > 0;

    /// <summary>"PR state unknown" for a linked PR with no state, "PR no longer open" when its repo's open ones are all here; empty otherwise, and on a done card, which already reads as merged.</summary>
    public string PrStateNote => !ShowsPr || HasPr || IsDoneColumn ? string.Empty
        : IsPrGone ? Labels.BoardPrNotOpen : Labels.BoardPrStateUnknown;

    /// <summary>True when there is a note about the PR's state.</summary>
    public bool HasPrStateNote => PrStateNote.Length > 0;

    /// <summary>Takes the repo whose open pull requests the board holds in full, or null when Sindri can't say that of the board's repo.</summary>
    /// <param name="repo">owner/name.</param>
    internal void ReadRepo(string? repo)
    {
        if (string.Equals(_readRepo, repo, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _readRepo = repo;
        RebuildVisualDerived();
    }

    private bool IsPrGone => _readRepo is not null && _pr is null && PrimaryPr.StartsWith(_readRepo + "#", StringComparison.OrdinalIgnoreCase);

    private void AddPrStateNote(List<BoardChip> chips)
    {
        if (HasPrStateNote)
        {
            chips.Add(new BoardChip(PrStateNote, BoardTone.Neutral));
        }
    }
}
