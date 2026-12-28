using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels.Palette;

/// <summary>Where the typed letters stand in a title as it is written, for the bold on a row (issue 6088).</summary>
internal static class PaletteMatch
{
    /// <summary>The first run of the title that the query names, spaces and case aside, widened to whole characters; empty when there is none.</summary>
    /// <param name="title">The title.</param>
    /// <param name="query">The query, lower case, without spaces.</param>
    /// <returns>Where it starts and how long it is.</returns>
    internal static (int Start, int Length) In(string title, string query)
    {
        int[] at = [.. Enumerable.Range(0, title.Length).Where(i => !char.IsWhiteSpace(title[i]))];
        var squeezed = string.Create(at.Length, (title, at), static (span, from) =>
        {
            for (var i = 0; i < span.Length; i++)
            {
                span[i] = char.ToLowerInvariant(from.title[from.at[i]]);
            }
        });
        var found = query.Length == 0 ? -1 : squeezed.IndexOf(query, StringComparison.Ordinal);
        if (found < 0)
        {
            return (0, 0);
        }

        var (first, after) = (at[found], at[found + query.Length - 1] + 1);
        var wholes = StringInfo.ParseCombiningCharacters(title);   // a letter and its marks, or a surrogate pair, are never cut in two
        var start = wholes.Last(i => i <= first);
        var end = wholes.Where(i => i >= after).DefaultIfEmpty(title.Length).First();
        return (start, end - start);
    }
}
