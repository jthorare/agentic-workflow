using System.Net;
using Aw.Connectors.Core.GitHub;
using Aw.Connectors.Infrastructure.GitHub;

namespace Aw.Connectors.Testing.GitHub;

/// <summary>The real GitHub REST reader pointed at a <see cref="FakeGitHubServer"/>, so a test reads through the wire parsing without reaching Infrastructure internals.</summary>
public static class GitHubWireReader
{
    /// <summary>Creates the reader over the server; the host resolves to a public address so the host policy lets it through.</summary>
    public static IGitHubReader Over(FakeGitHubServer server, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(clock);
        return new GitHubClient(new HttpClient(server), new GitHubClientSettings(), new PublicHost(), clock);
    }

    private sealed class PublicHost : IHostResolver
    {
        public ValueTask<IReadOnlyList<IPAddress>> Resolve(string host, CancellationToken cancellationToken) => ValueTask.FromResult<IReadOnlyList<IPAddress>>([IPAddress.Parse("140.82.112.5")]);
    }
}
