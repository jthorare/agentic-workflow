namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The other card of one issue (<see cref="BoardCardViewModel"/>, continued).</summary>
internal sealed partial class BoardCardViewModel
{
    /// <summary>The other card of the same issue on this board, in words; empty when there is none.</summary>
    public string TwinNote
    {
        get;
        set
        {
            if (!string.Equals(field, value, StringComparison.Ordinal))
            {
                Set(ref field, value);
                OnChanged(nameof(HasTwinNote));
            }
        }
    } = string.Empty;

    /// <summary>True when another card on the board stands for the same issue.</summary>
    public bool HasTwinNote => TwinNote.Length > 0;
}
