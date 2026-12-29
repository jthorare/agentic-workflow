namespace Aw.Sindri.Ui.ViewModels.Board;

internal sealed partial class BoardCardViewModel
{
    /// <summary>Says what became of a switch of the card's agent, under the panel's buttons; empty takes the last words away.</summary>
    internal void SaySwitch(string words) => QuickActionStatusText = words;
}
