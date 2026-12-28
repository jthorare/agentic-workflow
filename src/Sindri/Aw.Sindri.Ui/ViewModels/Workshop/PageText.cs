using System.Text;
using Aw.Redaction;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>Makes a text of a page fit for an agent: secrets out first, then short. In the other order half a secret could stay and no rule would know it.</summary>
internal static class PageText
{
    // why: page-part.js cuts each text here, so the last word of a text this long may be half a secret
    private const int ScriptLimit = 2000;

    /// <summary>One clean line of at most <paramref name="most"/> characters.</summary>
    /// <param name="text">The text as the page gave it.</param>
    /// <param name="most">The most characters.</param>
    /// <returns>The line; empty when nothing visible is left.</returns>
    internal static string Clean(string? text, int most)
    {
        // why: twice, because a key of many lines is known by its line breaks and a key with invisible characters in it only without them
        var raw = Scrubbed(text is { Length: >= ScriptLimit } ? WithoutLastWord(text[..ScriptLimit]) : text ?? string.Empty);
        return Short(Unfenced(Scrubbed(BoardText.Clean(raw))), most);
    }

    private static string Scrubbed(string text) => Redactor.Default.Scrub(text).Text;

    private static string WithoutLastWord(string text)
    {
        var end = text.Length;
        while (end > 0 && !char.IsWhiteSpace(text[end - 1]))
        {
            end--;
        }

        return text[..end];
    }

    // why: the text stands between marks that say "this is data"; a page must not be able to write the closing one
    private static string Unfenced(string line)
    {
        var kept = new StringBuilder(line);
        return kept.Replace('<', '(').Replace('>', ')').Replace('[', '(').Replace(']', ')').Replace('"', '\'').ToString();
    }

    private static string Short(string line, int most)
    {
        if (line.Length <= most)
        {
            return line;
        }

        var end = most - 1;
        return line[..(char.IsHighSurrogate(line[end - 1]) ? end - 1 : end)].TrimEnd() + "…";
    }
}
