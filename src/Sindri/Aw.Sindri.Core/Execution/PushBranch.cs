namespace Aw.Sindri.Core.Execution;

/// <summary>The branch policy shared by a PR launch and the sandbox push shim.</summary>
public static class PushBranch
{
    private static readonly string[] _protectedBranches = ["main", "master", "HEAD"];
    private static readonly string[] _forbiddenPrefixes = ["refs/", "heads/", "remotes/", "tags/", "origin/"];

    /// <summary>Whether <paramref name="branch"/> is a safe, non-protected PR head branch name that a PR-scoped step may push to.</summary>
    /// <param name="branch">The candidate branch name without 'refs/heads/'.</param>
    /// <param name="baseBranch">Optional PR base branch name to reject as a push target.</param>
    /// <returns>True when the branch is a valid relative branch name and not a protected or base branch.</returns>
    public static bool IsAllowedPushTarget(string? branch, string? baseBranch = null) =>
        !string.IsNullOrWhiteSpace(branch)
        && HasSafeBranchShape(branch)
        && !_protectedBranches.Any(p => string.Equals(branch, p, StringComparison.OrdinalIgnoreCase))
        && (string.IsNullOrWhiteSpace(baseBranch) || !string.Equals(branch, baseBranch.Trim(), StringComparison.OrdinalIgnoreCase));

    private static bool HasSafeBranchShape(string branch) =>
        branch.Length <= 200
        && branch[0] is not ('-' or '/' or '.')
        && branch[^1] is not ('/' or '.')
        && !branch.EndsWith(".lock", StringComparison.OrdinalIgnoreCase)
        && !_forbiddenPrefixes.Any(p => branch.StartsWith(p, StringComparison.OrdinalIgnoreCase))
        && !_forbiddenSubstrings.Any(s => branch.Contains(s, StringComparison.Ordinal))
        && !branch.Any(IsForbiddenBranchChar);

    private static readonly string[] _forbiddenSubstrings = ["..", "@{", "//"];

    private static bool IsForbiddenBranchChar(char c) =>
        char.IsControl(c) || char.IsWhiteSpace(c) || c is '~' or '^' or ':' or '?' or '*' or '[' or '\\';

}
