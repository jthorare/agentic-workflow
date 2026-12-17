namespace Aw.Sindri.Core.Sandbox.Plan;

/// <summary>
/// The one function that adds to the Bash allow rules the form the kept rtk-rewrite hook turns each command into (issue 5402). Inside a Step the hook rewrites and grants nothing,
/// so a rewritten command runs only when a rule names it.
/// </summary>
internal static class AllowRuleExpansion
{
    private const string Hook = "rtk-rewrite";

    // The rewrites of config/hooks/rtk-rewrite.sh; a test compares the two.
    // why: no eslint here. 'rtk lint <name>' runs any program of that name, so listing it would let every program run; the hook leaves eslint as typed in a Sindri launch.
    private static readonly (string From, string To)[] _rewrites =
    [
        ("git status", "rtk git status"), ("git log", "rtk git log"), ("git diff", "rtk git diff"), ("git push", "rtk git push"), ("git show", "rtk git show"),
        ("vitest run", "rtk vitest run"),
        ("npm run test", "rtk npm test"), ("npm test", "rtk npm test"),
        ("npx tsc", "rtk tsc"), ("tsc", "rtk tsc"),
        ("cargo test", "rtk cargo test"), ("cargo build", "rtk cargo build"),
        ("next build", "rtk next build"),
    ];

    private static readonly string[] _anyArguments = [":*", " *"];

    /// <summary>Adds the rewritten form of every allowed Bash command the hook rewrites; the plain form stays, because the hook rewrites only the first command of a compound line.</summary>
    /// <param name="rules">The allow rules.</param>
    /// <param name="hooks">The session's hooks.</param>
    /// <returns>The rules, with each extra form after the one it follows.</returns>
    internal static IReadOnlyList<InnerRule> Expand(IReadOnlyList<InnerRule> rules, PlanHooks hooks) =>
        hooks.Kept.Contains(Hook, StringComparer.Ordinal) ? [.. rules.SelectMany(static r => Forms(r).Prepend(r)).Distinct()] : rules;

    private static IEnumerable<InnerRule> Forms(InnerRule rule) =>
        rule.Effect == InnerRuleEffect.Allow && string.Equals(rule.Tool, "Bash", StringComparison.Ordinal)
            ? _rewrites.Select(r => Form(rule.Pattern, r.From, r.To)).OfType<string>().Select(p => rule with { Pattern = p })
            : [];

    // 'git log --oneline:*' is the hook's 'git log' with the rest kept; 'git:*' covers the hook's 'git log', so it gets that one form and never 'rtk git:*'.
    private static string? Form(string pattern, string from, string to)
    {
        if (pattern.StartsWith(from, StringComparison.Ordinal))
        {
            var rest = pattern[from.Length..];
            return rest.Length == 0 || " :*".Contains(rest[0], StringComparison.Ordinal) ? to + rest : null;
        }

        var suffix = _anyArguments.FirstOrDefault(s => pattern.EndsWith(s, StringComparison.Ordinal));
        return suffix is not null && pattern.Length > suffix.Length && from.StartsWith(pattern[..^suffix.Length] + " ", StringComparison.Ordinal) ? to + ":*" : null;
    }
}
