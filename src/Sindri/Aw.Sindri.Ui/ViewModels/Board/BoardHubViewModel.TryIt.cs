namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>"Try it" from a card (<see cref="BoardHubViewModel"/>, continued; issue 7050).</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>Runs a card's app in the Workshop; the shell sets it.</summary>
    internal Action<BoardCardViewModel>? OpenTryIt { get; set; }
}
