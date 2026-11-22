using System.Text;

namespace Aw.Sindri.Infrastructure.Messages;

/// <summary>
/// The owner's search text as an FTS5 match expression (messages spec §9.8, Release 1): each word becomes one quoted phrase (a '"' inside it doubled), the
/// phrases joined by spaces, which FTS5 reads as AND. So 'NEAR', 'OR', '*', ':' and unbalanced quotes are text, never syntax, and no input can make the
/// MATCH a syntax error. A word with no letter or digit matches nothing in unicode61 and is dropped; at most <see cref="MaxWords"/> words of at most
/// <see cref="MaxWordLength"/> characters each are kept.
/// </summary>
internal static class Fts5Query
{
    internal const int MaxWords = 16;
    internal const int MaxWordLength = 64;

    /// <summary>The match expression, or null when the text holds no word to search.</summary>
    /// <param name="text">What the owner typed.</param>
    /// <returns>The expression.</returns>
    internal static string? Of(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var phrases = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(static w => w.Length > MaxWordLength ? w[..MaxWordLength] : w)
            .Where(static w => w.Any(char.IsLetterOrDigit))
            .Take(MaxWords)
            .Select(static w => new StringBuilder(w.Length + 2).Append('"').Append(w.Replace("\"", "\"\"", StringComparison.Ordinal)).Append('"').ToString())
            .ToList();
        return phrases.Count == 0 ? null : string.Join(' ', phrases);
    }
}
