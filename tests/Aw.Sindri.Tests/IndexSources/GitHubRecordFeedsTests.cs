using System.Text.Json;
using Aw.Connectors.Core;
using Aw.Connectors.Core.GitHub;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Sync;
using Aw.Context.Core.Trust;
using Aw.Kernel;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Host.IndexSources;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Connections;
using Aw.Sindri.Tests.Connections;

namespace Aw.Sindri.Tests.IndexSources;

public sealed class GitHubRecordFeedsTests
{
    private const string NoPointer = """{"sources":{"github":{"repos":["acme/api"]}}}""";

    private readonly FakeSecretWriter _pointers = new();
    private readonly InMemoryConnectionStore _connections = new();
    private readonly FakeConnectionSecrets _connectionSecrets = new();
    private readonly CountedGh _gh = new();

    private static Scrubbers Scrub() => new(new PassFilter(), new PassFilter(), ScrubRuleset.From("0123456789abcdef"));

    private static ContextSettings Settings(string json) => SettingsReader.Read(JsonDocument.Parse(json).RootElement.Clone()).Value;

    private GitHubRecordFeeds Feeds(List<string> made) => new(new ConnectionCredentials(_connections, _connectionSecrets, _pointers, _gh), _pointers, new Factory(), (_, _, token) =>
    {
        made.Add(token);
        return new NoReader();
    });

    private async Task Connect(ConnectionStatus status)
    {
        var connection = ConnectionSamples.Oauth(ConnectionSamples.Name("github", "work"), status);
        _ = (await _connections.Insert(connection, CancellationToken.None)).Value;
        _ = _connectionSecrets.Store(connection.Name, new TokenSet("gho_test", RefreshToken: null, ExpiresAt: null)).Value;
    }

    [Fact, Trait("Lane", "unit")]
    public async Task For_reads_with_the_github_connections_token_when_no_profile_token_is_set()
    {
        await Connect(ConnectionStatus.Connected);
        var made = new List<string>();

        var feeds = Feeds(made).For(Settings(NoPointer), [], Scrub());

        var feed = Assert.Single(feeds);
        Assert.Equal("github", feed.Source.Value);
        Assert.True((await Read(feed)).IsSuccess);
        Assert.Equal("gho_test", Assert.Single(made));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task For_gives_a_feed_that_says_why_when_no_token_is_found()
    {
        await Connect(ConnectionStatus.NeedsSignIn);
        var made = new List<string>();

        var feed = Assert.Single(Feeds(made).For(Settings(NoPointer), [], Scrub()));
        var read = await Read(feed);
        var again = await feed.Reread([], CancellationToken.None);

        Assert.Equal("SND-INDEX-009", read.Error.Code);
        Assert.Contains("Connections page", read.Error.Message, StringComparison.Ordinal);
        Assert.Equal("SND-INDEX-009", again.Failed?.Code);
        Assert.Empty(made);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task For_gives_a_feed_that_says_when_no_listed_repo_matches_a_profile_repo_gh6441()
    {
        await Connect(ConnectionStatus.Connected);
        var made = new List<string>();

        var feed = Assert.Single(Feeds(made).For(Settings(NoPointer), [new ContextRepo(ContextRepoName.From("other"), "/work/other")], Scrub()));
        var read = await Read(feed);

        Assert.Equal("SND-INDEX-011", read.Error.Code);
        Assert.Contains("acme/api", read.Error.Message, StringComparison.Ordinal);
        Assert.Empty(made);
    }

    private static async Task<Result<RecordPage>> Read(RecordFeed feed) => await feed.Pull(new RecordPull(After: null, Limit: 10, NotBefore: null), CancellationToken.None);

    private sealed class CountedGh : ICommandCredentials
    {
        private readonly GhRows.Commands _gh = new();

        public int Asked { get; private set; }

        public string? Token(string credential)
        {
            Asked++;
            return _gh.Token(credential);
        }
    }

    private sealed class Factory : IGitHubConnectorFactory
    {
        public IConnector Create(GitHubSettings settings, IGitHubReader reader, TimeSpan window) => new NoConnector();
    }

    private sealed class NoConnector : IConnector
    {
        public ConnectorDescription Describe() => new("github", "GitHub");

        public ValueTask<Result<ConnectorPage>> Pull(SourceCursor? after, int limit, DateTimeOffset? before, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<ConnectorPage>>(new ConnectorPage([], [], new SourceCursor("c1"), CursorReset: false));

        public ValueTask<Result<IReadOnlyDictionary<string, string>>> Versions(IReadOnlyList<string> keys, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<Unit>> Probe(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class NoReader : IGitHubReader
    {
        public ValueTask<Result<GitHubPullPage>> Issues(string repo, GitHubCursor after, int limit, DateTimeOffset? before, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<GitHubCommentPage>> Comments(string repo, DateTimeOffset since, DateTimeOffset until, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<GitHubCommentPage>> IssueComments(string repo, int number, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<GitHubPullDetailRead>> PullRequest(string repo, int number, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<GitHubPullDetailRead>> PullRequest(string repo, int number, string? knownHead, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<GitHubReviewRead>> PullReviews(string repo, int number, string head, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class PassFilter : IIngestFilter, IEgressScrubber
    {
        public ScrubbedField Clean(string raw, bool singleLine) => new(raw, Redacted: false, Blocked: false);

        public ScrubbedField Scrub(string value) => Clean(value, singleLine: false);

        public bool IsSecretName(string name) => false;
    }
}
