namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The card's parent and subtasks (<see cref="BoardCardViewModel"/>, continued).</summary>
internal sealed partial class BoardCardViewModel
{
    private BoardFamily _family = BoardFamily.None;

    /// <summary>What the card says about its parent and its subtasks.</summary>
    public BoardFamily Family
    {
        get => _family;
        private set => SetProperty(ref _family, value);
    }
}
