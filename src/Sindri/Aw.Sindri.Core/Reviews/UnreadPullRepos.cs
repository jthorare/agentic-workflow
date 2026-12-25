namespace Aw.Sindri.Core.Reviews;

/// <summary>Which boards' repos have pull requests Sindri could read and doesn't. A pull request is kept only for a repo the profile also has by name, so only those are offered.</summary>
public static class UnreadPullRepos
{
    /// <summary>The boards' repos to offer, each once, by name.</summary>
    /// <param name="boards">The repo of each board, "owner/name", or null.</param>
    /// <param name="read">The repos in 'context.sources.github.repos'.</param>
    /// <param name="profileRepos">The names of the profile's repos.</param>
    /// <returns>The repos Sindri doesn't read.</returns>
    public static IReadOnlyList<string> Of(IEnumerable<string?> boards, IReadOnlyCollection<string> read, IReadOnlyCollection<string> profileRepos) =>
        [.. boards.OfType<string>()
            .Where(b => InProfile(b, profileRepos) && !read.Contains(b, StringComparer.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Whether <paramref name="repo"/> is an "owner/name" whose name is a repo of the profile.</summary>
    /// <param name="repo">The GitHub repo.</param>
    /// <param name="profileRepos">The names of the profile's repos.</param>
    /// <returns>True when its pull requests have a repo to belong to.</returns>
    public static bool InProfile(string repo, IReadOnlyCollection<string> profileRepos)
    {
        ArgumentNullException.ThrowIfNull(repo);
        var parts = repo.Split('/');
        return parts.Length == 2
            && parts.All(static p => p.Length > 0 && p.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-'))
            && profileRepos.Contains(parts[1], StringComparer.OrdinalIgnoreCase);
    }
}
