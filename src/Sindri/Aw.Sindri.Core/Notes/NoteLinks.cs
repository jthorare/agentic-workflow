using System.Text.RegularExpressions;

namespace Aw.Sindri.Core.Notes;

/// <summary>Finds the wiki links of a note's text (#3036).</summary>
public static partial class NoteLinks
{
    /// <summary>Parses every link outside code fences and inline code.</summary>
    /// <param name="text">The note's text.</param>
    /// <returns>The links in text order, each with its span.</returns>
    public static IReadOnlyList<NoteLink> Parse(string text)
    {
        var code = NoteCode.Spans(text);
        var links = new List<NoteLink>();
        foreach (var m in Link.Matches(text).Where(m => !NoteCode.Touches(code, m.Index, m.Length)))
        {
            var heading = m.Groups["heading"];
            var alias = m.Groups["alias"];
            links.Add(new NoteLink(m.Groups["target"].Value, alias.Success ? alias.Value : null, heading.Success ? heading.Value : null, m.Index, m.Length));
        }

        return links;
    }

    // [[target]], [[target#heading]], [[target|alias]], [[target#heading|alias]]: one line, no brackets inside.
    [GeneratedRegex(@"\[\[(?<target>[^\[\]\r\n|#]+)(?:#(?<heading>[^\[\]\r\n|]*))?(?:\|(?<alias>[^\[\]\r\n]*))?\]\]", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Link { get; }
}
