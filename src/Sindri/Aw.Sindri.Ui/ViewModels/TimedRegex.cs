using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>
/// A pattern that <see cref="RegexOptions.NonBacktracking"/> can't take (it looks ahead or behind), with a time limit. Running out of time counts as "no match": the text
/// then shows as it was written and the page stays up. Every other pattern runs NonBacktracking with no limit (#5671).
/// </summary>
/// <param name="pattern">The pattern.</param>
/// <param name="options">Its options.</param>
/// <param name="limit">The time one search may take; one second when null.</param>
internal sealed class TimedRegex([StringSyntax(StringSyntaxAttribute.Regex)] string pattern, RegexOptions options, TimeSpan? limit = null)
{
    private readonly Regex _regex = new(pattern, options, limit ?? TimeSpan.FromSeconds(1));

    /// <summary>The matches in <paramref name="text"/>.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The matches in order; empty when the time ran out.</returns>
    internal IReadOnlyList<Match> Matches(string text)
    {
        try
        {
            return [.. _regex.Matches(text).Cast<Match>()];
        }
        catch (RegexMatchTimeoutException)
        {
            return [];
        }
    }

    /// <summary>Replaces each match in <paramref name="text"/>.</summary>
    /// <param name="text">The text.</param>
    /// <param name="replacement">What a match becomes.</param>
    /// <returns>The new text; <paramref name="text"/> unchanged when the time ran out.</returns>
    internal string Replace(string text, MatchEvaluator replacement)
    {
        try
        {
            return _regex.Replace(text, replacement);
        }
        catch (RegexMatchTimeoutException)
        {
            return text;
        }
    }
}
