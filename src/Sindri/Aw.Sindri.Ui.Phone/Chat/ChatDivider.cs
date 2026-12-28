namespace Aw.Sindri.Ui.Phone.Mate;

/// <summary>A line across the chat: a new conversation starts below it, or messages are left out. A class, because two with the same words are two places.</summary>
/// <param name="text">Its words.</param>
internal sealed class MateDivider(string text)
{
    /// <summary>Gets its words.</summary>
    public string Text { get; } = text;
}
