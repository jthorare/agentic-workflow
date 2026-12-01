using System.Text.RegularExpressions;

namespace Aw.Sindri.Core.Notes;

/// <summary>Finds plain-text mentions of a note's title and links one of them (#3036).</summary>
public static class NoteMentions
{
    /// <summary>Finds whole-word, case-insensitive hits of the title or an alias, never inside a link or code.</summary>
    /// <param name="text">The note's text.</param>
    /// <param name="title">The note's title.</param>
    /// <param name="aliases">Other names of the note.</param>
    /// <returns>The hits in text order; the longest name wins where two overlap.</returns>
    public static IReadOnlyList<NoteMention> Find(string text, string title, IReadOnlyList<string> aliases)
    {
        var skip = NoteCode.Spans(text).Concat(NoteLinks.Parse(text).Select(l => (l.Start, l.Start + l.Length))).ToList();
        var hits = new[] { title }.Concat(aliases)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .SelectMany(n => Word(n).Matches(text))
            .Where(m => !NoteCode.Touches(skip, m.Index, m.Length))
            .OrderBy(m => m.Index).ThenByDescending(m => m.Length);

        var found = new List<NoteMention>();
        var taken = 0;   // the end of the last hit kept: a hit that starts before it overlaps a longer one
        foreach (var m in hits)
        {
            if (m.Index >= taken)
            {
                found.Add(new NoteMention(m.Index, m.Length));
                taken = m.Index + m.Length;
            }
        }

        return found;
    }

    /// <summary>Wraps one mention as a link.</summary>
    /// <param name="text">The note's text.</param>
    /// <param name="mention">The mention to link.</param>
    /// <param name="target">The note the link names.</param>
    /// <returns>The text with <c language="text">[[target]]</c> in place of the mention when it matches exactly, else <c language="text">[[target|original]]</c>.</returns>
    public static string Link(string text, NoteMention mention, string target)
    {
        if (mention.Start < 0 || mention.Length <= 0 || mention.Start + mention.Length > text.Length)
        {
            return text;
        }

        var original = text.Substring(mention.Start, mention.Length);
        var link = string.Equals(original, target, StringComparison.Ordinal) ? $"[[{target}]]" : $"[[{target}|{original}]]";
        return string.Concat(text.AsSpan(0, mention.Start), link, text.AsSpan(mention.Start + mention.Length));
    }

    // The name as whole words: not preceded or followed by a letter, a digit or an underscore.
    private static Regex Word(string name) =>
        new(@"(?<![\p{L}\p{N}_])" + Regex.Escape(name.Trim()) + @"(?![\p{L}\p{N}_])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
}
