namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>A very long text shows its start until a tap. The chat's messages and a card's notes share it.</summary>
internal static class LongText
{
    // why: a text is laid out whole, also the part below the screen, and a few very long ones make a page slow to open
    private const int Longest = 2000;

    /// <summary>Whether only the start shows at first.</summary>
    /// <param name="text">The text.</param>
    /// <returns>True for a very long one.</returns>
    internal static bool IsLong(string text) => text.Length > Longest;

    /// <summary>The start of a very long text, never half a character; any other text whole.</summary>
    /// <param name="text">The text.</param>
    /// <returns>What shows at first.</returns>
    internal static string Start(string text) => IsLong(text) ? text[..(char.IsHighSurrogate(text[Longest - 1]) ? Longest - 1 : Longest)] + "…" : text;
}
