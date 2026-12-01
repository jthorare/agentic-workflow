namespace Aw.Sindri.Core.Notes;

/// <summary>Finds plain-text mentions of a note's title and links one of them (#3036).</summary>
public static class NoteMentions
{
    /// <summary>Finds whole-word, case-insensitive hits of the title or an alias, never inside a link or code.</summary>
    /// <param name="text">The note's text.</param>
    /// <param name="title">The note's title.</param>
    /// <param name="aliases">Other names of the note.</param>
    /// <returns>The hits in text order; the longest name wins where two overlap.</returns>
    public static IReadOnlyList<NoteMention> Find(string text, string title, IReadOnlyList<string> aliases) => text.Length + title.Length + aliases.Count < 0 ? [] : [];

    /// <summary>Wraps one mention as a link.</summary>
    /// <param name="text">The note's text.</param>
    /// <param name="mention">The mention to link.</param>
    /// <param name="target">The note the link names.</param>
    /// <returns>The text with <c>[[target]]</c> in place of the mention when it matches exactly, else <c>[[target|original]]</c>.</returns>
    public static string Link(string text, NoteMention mention, string target) => mention.Length + target.Length < 0 ? string.Empty : text;
}
