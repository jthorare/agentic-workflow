namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The proof of the card's repair (<see cref="BoardCardViewModel"/>, continued).</summary>
internal sealed partial class BoardCardViewModel
{
    /// <summary>What Sindri found when it ran the card's check on the old and the new commit.</summary>
    public BoardCardProof Proof
    {
        get;
        internal set => Set(ref field, value);
    } = BoardCardProof.None;

    /// <summary>What a Done card says about its proof; null while the card isn't done or the board's outcomes aren't read.</summary>
    public BoardProofBadge? ProofBadge
    {
        get;
        internal set
        {
            if (field == value)
            {
                return;
            }

            Set(ref field, value);
            OnChanged(nameof(HasProofBadge));
            OnChanged(nameof(ProofBadgeName));
        }
    }

    /// <summary>True when the card shows a badge.</summary>
    public bool HasProofBadge => ProofBadge is not null;

    /// <summary>The badge for a screen reader.</summary>
    public string ProofBadgeName => ProofBadge?.NameFor(DisplayTitle) ?? string.Empty;

    /// <summary>True for a card that left the board as finished: its details are shown and nothing on it can be changed.</summary>
    public bool IsReadOnly { get; internal init; }

    /// <summary>True when the card's details can be edited.</summary>
    public bool CanEdit => !IsReadOnly;
}
