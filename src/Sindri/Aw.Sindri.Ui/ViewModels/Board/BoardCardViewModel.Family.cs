namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The card's parent and subtasks (<see cref="BoardCardViewModel"/>, continued).</summary>
internal sealed partial class BoardCardViewModel
{
    /// <summary>What the card says about its parent and its subtasks.</summary>
    public BoardFamily Family
    {
        get;
        private set => Set(ref field, value);
    } = BoardFamily.None;
}
