using Aw.Connectors.Core;
using Aw.Connectors.Core.GitHub;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Sources;
using Aw.Context.Core.Sync;
using Aw.Context.Core.Trust;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Secrets;

namespace Aw.Sindri.Host.IndexSources;

/// <summary>
/// The GitHub record feed the sync driver picks up (owned-index spec §5.2): when the profile lists GitHub repos, a <see cref="ConnectorFeed"/> over the GitHub connector, the first pull reaching back by 'context.index.windowDays'.
/// The token (the connected GitHub connection's, a gh login included, else the profile's pointer) is looked up at the first read: with none, the source still has its status row, and the row says why (#6287). No entry gives no feed.
/// </summary>
/// <param name="credentials">Finds the token for github.com: the connected GitHub connection's, else the profile's pointer.</param>
/// <param name="pointers">Resolves the profile's pointer, the only token another host gets.</param>
/// <param name="connectors">Makes the connector.</param>
/// <param name="readers">Makes the GitHub reader for a host, the private-host switch and the token.</param>
internal sealed class GitHubRecordFeeds(IConnectionCredentials credentials, ISecretPointers pointers, IGitHubConnectorFactory connectors, Func<string?, bool, string, IGitHubReader> readers) : IExternalRecordFeeds
{
    private static readonly SourceId _source = SourceId.From("github");

    // A connection is made for github.com, so its token goes nowhere else
    private readonly ConnectionCredentials _profileOnly = new(connections: null, connectionSecrets: null, pointers);

    /// <inheritdoc />
    public IReadOnlyList<RecordFeed> For(ContextSettings settings, IReadOnlyList<ContextRepo> repos, Scrubbers scrubbers)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(repos);
        if (settings.GitHub is not { Repos.Count: > 0 } github
            || GitHubSettings.Create(github.Repos, github.Token, github.Host, github.AllowPrivateHost, commentCap: null) is not { IsSuccess: true } checkedSettings)
        {
            return [];
        }

        var place = new ProfileRepoMap(github.Repos, repos.Select(static r => r.Name)).Place;
        var window = TimeSpan.FromDays(settings.Index.WindowDays);
        return [new DeferredRecordFeed(_source, () => Open(github, checkedSettings.Value, window, new ConnectorParts(place, scrubbers, settings.LinearTeams)))];
    }

    private Result<RecordFeed> Open(GitHubSource github, GitHubSettings checkedSettings, TimeSpan window, ConnectorParts parts)
    {
        var onGitHubCom = GitHubHosts.IsGitHubCom(github.Host);
        if ((onGitHubCom ? credentials : _profileOnly).TokenFor("github", github.Token) is not { } token)
        {
            return SindriErrors.IndexTokenUnresolved.With(onGitHubCom
                ? "no GitHub token: connect GitHub on the Connections page or run 'gh auth login' again (sindri doctor shows which)"
                : $"no token for {github.Host}: set context.sources.github.token in the profile (a connected GitHub account is used for github.com only)");
        }

        var connector = connectors.Create(checkedSettings, readers(github.Host, github.AllowPrivateHost, token), window);
        return new ConnectorFeed(_source, connector, parts.Place, parts.Scrubbers, parts.LinearTeams);
    }

    private sealed record ConnectorParts(Func<ConnectorItem, Placement?> Place, Scrubbers Scrubbers, IReadOnlyCollection<string>? LinearTeams);
}
