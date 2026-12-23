namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>One answer button of a card's question.</summary>
/// <param name="Value">What is sent.</param>
/// <param name="Text">The choice as shown.</param>
/// <param name="Recommended">True for the choice the asker recommends.</param>
/// <param name="CanChoose">False while an answer is being sent.</param>
internal sealed record CardReplyChoice(string Value, string Text, bool Recommended, bool CanChoose)
{
    /// <summary>The button's label.</summary>
    public string Label => Recommended ? Text + " (recommended)" : Text;
}
