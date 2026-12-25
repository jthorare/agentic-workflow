using Aw.Context.Core.Engine;
using Aw.Context.Core.Records;
using Aw.Sindri.Core.Forge;

namespace Aw.Sindri.Host.IndexSources;

/// <summary>
/// Which profile repo a GitHub 'owner/name' is (owned-index spec §4.4, §7.5): the repo has to be listed in 'context.sources.github.repos' and <see cref="GitHubPlaces"/> has to find a profile repo for it; anything else
/// has no match and its records are dropped (default deny), and is named in <see cref="Unplaced"/>. The audience of a match is 'repo:&lt;owner&gt;/&lt;name&gt;'.
/// </summary>
internal sealed class ProfileRepoMap
{
    private readonly Dictionary<string, (ContextRepoName Repo, AudienceKey Audience)> _byGitHub = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Builds the map.</summary>
    /// <param name="listed">'context.sources.github.repos', each 'owner/name'.</param>
    /// <param name="profileRepos">The names of the approved profile's repos.</param>
    /// <param name="origins">The origin of each profile repo's clone, by name; null places by name alone.</param>
    internal ProfileRepoMap(IEnumerable<string> listed, IEnumerable<ContextRepoName> profileRepos, IReadOnlyDictionary<string, PullRepo?>? origins = null)
    {
        ArgumentNullException.ThrowIfNull(listed);
        ArgumentNullException.ThrowIfNull(profileRepos);
        var names = profileRepos.ToDictionary(static r => r.Value, StringComparer.OrdinalIgnoreCase);
        var asked = listed.ToList();
        var placed = GitHubPlaces.Match(asked, names.Keys.ToDictionary(static n => n, n => origins?.GetValueOrDefault(n), StringComparer.OrdinalIgnoreCase));
        foreach (var gitHub in asked)
        {
            if (placed.TryGetValue(gitHub, out var name) && AudienceKey.TryFrom("repo:" + gitHub, out var audience))
            {
                _byGitHub[gitHub] = (names[name], audience);
            }
        }

        Unplaced = [.. asked.Where(r => !_byGitHub.ContainsKey(r))];
    }

    /// <summary>The listed repos that have no place.</summary>
    internal IReadOnlyList<string> Unplaced { get; }

    /// <summary>The profile repo and audience of a GitHub repo.</summary>
    /// <param name="gitHubRepo">'owner/name'.</param>
    /// <returns>The match, or null when the repo isn't listed or no profile repo matches it.</returns>
    internal (ContextRepoName Repo, AudienceKey Audience)? Find(string gitHubRepo) => _byGitHub.TryGetValue(gitHubRepo, out var found) ? found : null;

    /// <summary>Places a GitHub record: its profile repo, its audience and the connector's path prefix 'owner/name'.</summary>
    /// <param name="item">The record.</param>
    /// <returns>The placement, or null to skip the record (no repo, an unlisted repo, no matching profile repo).</returns>
    internal Placement? Place(Connectors.Core.ConnectorItem item) =>
        item.Repo is { } gitHubRepo && Find(gitHubRepo) is { } match ? new Placement(match.Repo, match.Audience, gitHubRepo) : null;
}
