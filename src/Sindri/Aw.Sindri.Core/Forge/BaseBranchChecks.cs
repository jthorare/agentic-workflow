namespace Aw.Sindri.Core.Forge;

/// <summary>Whether a base branch fails the checks a pull request fails (issue 6950).</summary>
public static class BaseBranchChecks
{
    /// <summary>
    /// The newest commit whose answer was used when the branch fails every one of the checks; null when one passes there, or has no finished run that can be read.
    /// </summary>
    /// <param name="newestFirst">The branch's commits, newest first.</param>
    /// <param name="failed">The names of the pull request's failed checks.</param>
    public static string? FailsToo(IReadOnlyList<BranchCommitChecks> newestFirst, IReadOnlySet<string> failed) => throw new NotSupportedException();
}
