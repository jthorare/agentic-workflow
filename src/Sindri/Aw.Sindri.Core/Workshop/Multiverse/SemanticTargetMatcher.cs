namespace Aw.Sindri.Core.Workshop.Multiverse;

/// <summary>
/// Pure ranked semantic target resolver (testId &gt; ARIA role+name &gt; appKey &gt; CSS selector).
/// Ignores hidden elements and never falls back to blind coordinates.
/// </summary>
public static class SemanticTargetMatcher
{
    /// <summary>Resolves <paramref name="target"/> against visible elements in <paramref name="candidates"/> in strict rank order.</summary>
    /// <param name="target">Semantic target to resolve.</param>
    /// <param name="candidates">Observed DOM candidates in one world.</param>
    /// <returns>Ranked match result, or a missing result when no visible semantic locator matches.</returns>
    public static SemanticMatchResult Match(SemanticTarget target, IReadOnlyList<DomElementCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(candidates);

        if (target.IsEmpty)
        {
            return SemanticMatchResult.Missing("Semantic target has no locator fields; blind coordinate replay is disallowed.");
        }

        var visible = candidates.Where(static c => c.IsVisible).ToList();
        return TryMatchTestId(target, visible)
            ?? TryMatchAria(target, visible)
            ?? TryMatchAppKey(target, visible)
            ?? TryMatchCssSelector(target, visible)
            ?? SemanticMatchResult.Missing($"Target '{target.RankedLabel()}' was not found among visible DOM elements.");
    }

    private static SemanticMatchResult? TryMatchTestId(SemanticTarget target, List<DomElementCandidate> visible)
    {
        if (target.TestId is not { } testId)
        {
            return null;
        }

        var hit = visible.FirstOrDefault(c => c.TestId == testId);
        return hit is not null ? SemanticMatchResult.Found(SemanticMatchRank.TestId, hit) : null;
    }

    private static SemanticMatchResult? TryMatchAria(SemanticTarget target, List<DomElementCandidate> visible)
    {
        var role = target.AriaRole?.Trim() ?? string.Empty;
        var name = target.AriaName?.Trim() ?? string.Empty;
        if (role.Length == 0 && name.Length == 0)
        {
            return null;
        }

        var hit = visible.FirstOrDefault(c => AriaMatches(c, role, name));
        return hit is not null ? SemanticMatchResult.Found(SemanticMatchRank.AriaRoleAndName, hit) : null;
    }

    private static bool AriaMatches(DomElementCandidate candidate, string role, string name)
    {
        var roleOk = role.Length == 0
            || string.Equals(candidate.AriaRole?.Trim(), role, StringComparison.OrdinalIgnoreCase);
        var nameOk = name.Length == 0
            || string.Equals(candidate.AriaName?.Trim(), name, StringComparison.OrdinalIgnoreCase);
        return roleOk && nameOk;
    }

    private static SemanticMatchResult? TryMatchAppKey(SemanticTarget target, List<DomElementCandidate> visible)
    {
        var key = target.AppKey?.Trim() ?? string.Empty;
        if (key.Length == 0)
        {
            return null;
        }

        var hit = visible.FirstOrDefault(c => string.Equals(c.AppKey?.Trim(), key, StringComparison.Ordinal));
        return hit is not null ? SemanticMatchResult.Found(SemanticMatchRank.AppKey, hit) : null;
    }

    private static SemanticMatchResult? TryMatchCssSelector(SemanticTarget target, List<DomElementCandidate> visible)
    {
        var selector = target.CssSelector?.Trim() ?? string.Empty;
        if (selector.Length == 0)
        {
            return null;
        }

        var hit = visible.FirstOrDefault(c => string.Equals(c.CssSelector?.Trim(), selector, StringComparison.Ordinal));
        return hit is not null ? SemanticMatchResult.Found(SemanticMatchRank.CssSelector, hit) : null;
    }
}
