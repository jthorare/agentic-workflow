namespace Aw.CodeIndex.Infrastructure.Parsing;

/// <summary>The checks a hand-written walk makes against <see cref="ParseLimits"/>.</summary>
internal static class ParseLimitGuard
{
    /// <summary>Throws when a nesting is deeper than the cap.</summary>
    /// <param name="depth">The depth now.</param>
    /// <param name="maxDepth">The cap.</param>
    public static void Depth(int depth, int maxDepth)
    {
        if (depth > maxDepth)
        {
            throw new ParseLimitExceededException(SkipReasons.TooDeep);
        }
    }
}
