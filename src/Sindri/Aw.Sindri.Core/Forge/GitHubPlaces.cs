namespace Aw.Sindri.Core.Forge;

/// <summary>
/// Which profile repo a listed GitHub 'owner/name' is (issue 6441): the one cloned from it, else the one that has its name. The clone's folder, and so the profile's name for it,
/// need not be the GitHub name. The origin's host is not compared, so an ssh host alias still counts.
/// </summary>
public static class GitHubPlaces
{
    /// <summary>Every profile repo that is a clone of a GitHub 'owner/name' (issue 6468): a computer may hold more than one, and a session in any of them is that repo's.</summary>
    /// <param name="gitHubRepo">'owner/name'.</param>
    /// <param name="paths">Each profile repo's checkout, by name.</param>
    /// <param name="origins">Where each was cloned from.</param>
    /// <returns>Their names; none when no checkout was cloned from it.</returns>
    public static IReadOnlySet<string> ClonesOf(string gitHubRepo, IReadOnlyDictionary<string, string> paths, IRepoOrigins origins)
    {
        ArgumentNullException.ThrowIfNull(gitHubRepo);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(origins);
        return paths.Where(p => origins.Of(p.Value) is { } origin && string.Equals($"{origin.Owner}/{origin.Name}", gitHubRepo, StringComparison.OrdinalIgnoreCase))
            .Select(static p => p.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Places each listed repo.</summary>
    /// <param name="listed">'context.sources.github.repos', each 'owner/name'.</param>
    /// <param name="repos">Each profile repo's name and the origin of its clone, when it has one.</param>
    /// <returns>The profile repo of each listed repo that has one.</returns>
    public static IReadOnlyDictionary<string, string> Match(IEnumerable<string> listed, IReadOnlyDictionary<string, PullRepo?> repos)
    {
        ArgumentNullException.ThrowIfNull(listed);
        ArgumentNullException.ThrowIfNull(repos);
        var byOrigin = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var byName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // why: of several clones of one origin, a GitHub record lands in the one named like the GitHub repo, else in the first by name
        foreach (var (name, origin) in repos.OrderBy(static r => r.Value is { } o && string.Equals(r.Key, o.Name, StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(static r => r.Key, StringComparer.OrdinalIgnoreCase))
        {
            _ = byName.TryAdd(name, name);
            if (origin is not null)
            {
                _ = byOrigin.TryAdd($"{origin.Owner}/{origin.Name}", name);
            }
        }

        var placed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var gitHub in listed)
        {
            var slash = gitHub.IndexOf('/', StringComparison.Ordinal);
            if (byOrigin.TryGetValue(gitHub, out var repo) || (slash > 0 && byName.TryGetValue(gitHub[(slash + 1)..], out repo)))
            {
                placed[gitHub] = repo;
            }
        }

        return placed;
    }
}
