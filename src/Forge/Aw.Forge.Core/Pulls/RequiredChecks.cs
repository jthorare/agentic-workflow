namespace Aw.Forge.Core.Pulls;

/// <summary>
/// What the base branch's policy (branch protection and rulesets) requires. <paramref name="Known"/> false means the policy
/// could not be read; that is never the same as "nothing is required".
/// </summary>
/// <param name="Known">Whether every policy source was read.</param>
/// <param name="Contexts">The required contexts, each with the App it must come from when the policy binds one.</param>
public sealed record RequiredChecks(bool Known, IReadOnlyList<RequiredContext> Contexts)
{
    /// <summary>
    /// The required contexts no check on the list answers: none has the context's name, or none of those came from the App the
    /// context is bound to. A check's conclusion doesn't matter here; whether it passed is the policy's question.
    /// </summary>
    /// <param name="checks">The checks on the head.</param>
    /// <returns>The unmatched contexts, in policy order.</returns>
    internal IReadOnlyList<RequiredContext> Unmatched(IReadOnlyList<ObservedCheck> checks)
    {
        ArgumentNullException.ThrowIfNull(checks);
        return [.. Contexts.Where(required => !checks.Any(check =>
            string.Equals(check.Name, required.Context, StringComparison.Ordinal)
            && (required.AppId is null || check.AppId == required.AppId)))];
    }
}
