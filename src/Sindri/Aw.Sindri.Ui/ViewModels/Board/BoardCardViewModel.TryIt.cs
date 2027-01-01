namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>A card's sessions for "Try it" (<see cref="BoardCardViewModel"/>, continued; issue 7050).</summary>
internal sealed partial class BoardCardViewModel
{
    /// <summary>The refs of the card's linked sessions.</summary>
    internal IReadOnlyList<string> SessionIds => [.. _sessions];
}
