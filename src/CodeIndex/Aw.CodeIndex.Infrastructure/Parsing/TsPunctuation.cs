namespace Aw.CodeIndex.Infrastructure.Parsing;

/// <summary>Which operator texts open or close a bracket.</summary>
internal static class TsPunctuation
{
    private static readonly HashSet<string> _openers = new(StringComparer.Ordinal) { "(", "[", "{" };

    private static readonly HashSet<string> _closers = new(StringComparer.Ordinal) { ")", "]", "}" };

    /// <summary>Whether the text is '(', '[' or '{'.</summary>
    /// <param name="text">An operator's text.</param>
    /// <returns>True for an opening bracket.</returns>
    public static bool Opens(string text) => _openers.Contains(text);

    /// <summary>Whether the text is ')', ']' or '}'.</summary>
    /// <param name="text">An operator's text.</param>
    /// <returns>True for a closing bracket.</returns>
    public static bool Closes(string text) => _closers.Contains(text);

    /// <summary>Whether the closer ends the opener's group.</summary>
    /// <param name="opener">An opening bracket.</param>
    /// <param name="closer">A closing bracket.</param>
    /// <returns>True when they are a pair.</returns>
    public static bool Pairs(string opener, string closer)
        => string.Equals(opener, "(", StringComparison.Ordinal) ? string.Equals(closer, ")", StringComparison.Ordinal)
            : string.Equals(opener, "[", StringComparison.Ordinal) ? string.Equals(closer, "]", StringComparison.Ordinal)
            : string.Equals(closer, "}", StringComparison.Ordinal);
}
