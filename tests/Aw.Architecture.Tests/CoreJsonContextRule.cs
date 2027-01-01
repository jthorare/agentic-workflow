namespace Aw.Architecture.Tests;

/// <summary>The check behind <see cref="CoreJsonContextRuleTests"/>: which of Core's JSON contexts break .agents/rules/csharp-types-errors.md (#2496, #2563, #2576).</summary>
internal static class CoreJsonContextRule
{
    // The reviewed list: Core's contexts, each named in csharp-types-errors.md's second exception. A new one is an edit here and there.
    private static readonly string[] _allowed = ["BoardDefinitionJsonContext", "GraphJsonContext", "GraphOpJsonContext"];

    /// <summary>
    /// The context names that break the rule, given Core's contexts and the rule's text; empty when the rule holds. At any count: a listed one Core no longer
    /// has, so a context folded away leaves no stale entry. With more than one context, also: a context not on the reviewed list, and a listed one the rule
    /// doesn't name as a code span (`Name`). Names are matched whole, never as substrings, so a name the rule mentions for another exception, or part of an
    /// allowed name, doesn't pass.
    /// </summary>
    public static IReadOnlyList<string> Violations(IReadOnlyList<string> contexts, string rule)
    {
        var split = contexts.Count > 1;
        var offList = contexts.Where(c => split && !_allowed.Contains(c, StringComparer.Ordinal));
        var missing = _allowed.Where(a => !contexts.Contains(a, StringComparer.Ordinal));
        var unnamed = _allowed.Where(a => split && !rule.Contains($"`{a}`", StringComparison.Ordinal));
        return [.. offList.Concat(missing).Concat(unnamed).Distinct(StringComparer.Ordinal)];
    }
}
