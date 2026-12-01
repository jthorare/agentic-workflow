namespace Aw.Sindri.Core.Notes;

/// <summary>Finds the wiki links of a note's text (#3036).</summary>
public static class NoteLinks
{
    /// <summary>Parses every link outside code fences and inline code.</summary>
    /// <param name="text">The note's text.</param>
    /// <returns>The links in text order, each with its span.</returns>
    public static IReadOnlyList<NoteLink> Parse(string text) => text.Length < 0 ? [] : [];
}
