namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The branch explicitly linked to a card (<see cref="BoardCardViewModel"/>, continued; issue 6830).</summary>
internal sealed partial class BoardCardViewModel
{
    /// <summary>The branch explicitly linked to the card ('owner/name:branch'), cleaned, or empty when none is linked.</summary>
    internal string LinkedBranch
    {
        get;
        set
        {
            var clean = BoardText.Clean(value);
            if (string.Equals(field, clean, StringComparison.Ordinal))
            {
                return;
            }

            Set(ref field, clean);
            OnChanged(nameof(HasLinkedBranch));
            OnChanged(nameof(BranchText));
            OnChanged(nameof(HasBranch));
        }
    } = string.Empty;

    /// <summary>True when the card has an explicitly linked branch.</summary>
    public bool HasLinkedBranch => LinkedBranch.Length > 0;
}
