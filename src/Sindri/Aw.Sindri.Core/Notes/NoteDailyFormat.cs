using System.Buffers;
using System.Text;
using System.Text.RegularExpressions;

namespace Aw.Sindri.Core.Notes;

/// <summary>Turns Obsidian's (moment.js) daily file name format into the .NET one that <see cref="NoteDailyPath"/> takes (notes page spec §4.2).</summary>
public static class NoteDailyFormat
{
    private static readonly SearchValues<char> _separators = SearchValues.Create("-_ .,()/0123456789");
    private static readonly SearchValues<char> _badInLiteral = SearchValues.Create("/\\\0");

    /// <summary>Converts a format such as "YYYY/MM/YYYY-MM-DD".</summary>
    /// <param name="moment">Obsidian's format: YYYY YY MMMM MMM MM M DD D dddd ddd, text in [brackets] as a literal, "/" between folders.</param>
    /// <returns>The .NET format, or null for any other letter, a time token, or text that escapes the vault; the caller refuses with SND-NOTE-002.</returns>
    public static string? ToDotNet(string moment)
    {
        if (moment.Length == 0 || moment.EndsWith('/') || moment.Contains("..", StringComparison.Ordinal) || NotePath.Normalize(moment) is null)
        {
            return null;
        }

        var result = new StringBuilder();
        var last = 0;
        foreach (var match in NoteDailyTemplate.TokenPattern().Matches(moment).Cast<Match>())
        {
            var between = moment.AsSpan(last, match.Index - last);
            if (!Plain(between) || !Append(result.Append(between), match.Value))
            {
                return null;   // the separators before a token are copied as they are
            }

            last = match.Index + match.Length;
        }

        return Plain(moment.AsSpan(last)) ? result.Append(moment.AsSpan(last)).ToString() : null;
    }

    // between tokens only separators and digits pass: any other letter is a token this toolkit does not know
    private static bool Plain(ReadOnlySpan<char> text) => !text.ContainsAnyExcept(_separators);

    private static bool Append(StringBuilder result, string token)
    {
        if (token is ['[', .. var literal, ']'])
        {
            if (literal.AsSpan().ContainsAny(_badInLiteral))
            {
                return false;
            }

            foreach (var c in literal)
            {
                result.Append('\\').Append(c);
            }

            return true;
        }

        if (string.Equals(token, "HH", StringComparison.Ordinal) || string.Equals(token, "mm", StringComparison.Ordinal))
        {
            return false;   // a date has no time of day
        }

        result.Append(NoteDailyTemplate.DotNetToken(token));
        return true;
    }
}
