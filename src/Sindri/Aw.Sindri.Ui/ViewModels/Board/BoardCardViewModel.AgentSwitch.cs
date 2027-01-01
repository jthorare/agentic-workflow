namespace Aw.Sindri.Ui.ViewModels.Board;

internal sealed partial class BoardCardViewModel
{
    /// <summary>Says why the card's agent was not switched, until the next press or another card; empty takes the words away.</summary>
    internal void SaySwitch(string words)
    {
        DropStartNote();
        if (words.Length > 0)
        {
            NoteText = _startNote = words;
        }
    }
}
