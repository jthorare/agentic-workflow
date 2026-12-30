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
}
