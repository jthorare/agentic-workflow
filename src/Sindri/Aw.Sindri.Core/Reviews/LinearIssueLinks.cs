namespace Aw.Sindri.Core.Reviews;

/// <summary>Finds the Linear issue keys a PR names in its title, its body and its branch (#5525 R2).</summary>
public static class LinearIssueLinks
{
    /// <summary>The keys, each once, in the order they were found.</summary>
    /// <param name="title">The PR title.</param>
    /// <param name="body">The PR body; null when it was not read.</param>
    /// <param name="branch">The head branch.</param>
    /// <param name="teams">The Linear team keys a plain key may name.</param>
    /// <returns>The upper-case keys.</returns>
    public static IReadOnlyList<string> Find(string? title, string? body, string? branch, IReadOnlyCollection<string> teams) =>
        throw new NotSupportedException();
}
