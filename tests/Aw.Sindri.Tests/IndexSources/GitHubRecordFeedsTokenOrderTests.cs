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

// #2499: the owner's profile still names the old token the work org rejects (AW-CONNECTORS-007), so a connected GitHub connection must win over it.
public sealed class GitHubRecordFeedsTokenOrderTests
{
    private const string WithPointer = """{"sources":{"github":{"repos":["acme/api"],"token":"keychain:aw/github"}}}""";

    private readonly FakeSecretWriter _pointers = new();
    private readonly InMemoryConnectionStore _connections = new();
    private readonly FakeConnectionSecrets _connectionSecrets = new();
    private readonly CountedGh _gh = new();

    public GitHubRecordFeedsTokenOrderTests()
    {
        _ = _pointers.Store("aw", "github", "ghp_profile").Value;
    }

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
        _ = _connectionSecrets.Store(connection.Name, new TokenSet("gho_connection", RefreshToken: null, ExpiresAt: null)).Value;
    }

    [Fact, Trait("Lane", "unit")]
    public async Task For_reads_with_the_connected_github_connection_even_when_the_profile_token_resolves()
    {
        await Connect(ConnectionStatus.Connected);
        var made = new List<string>();

        var feeds = Feeds(made).For(Settings(WithPointer), [], Scrub());

        var feed = Assert.Single(feeds);
        Assert.Equal("github", feed.Source.Value);
        Assert.True((await Read(feed)).IsSuccess);
        Assert.Equal("gho_connection", Assert.Single(made));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task For_falls_back_to_the_profile_token_when_the_connection_needs_sign_in()
    {
        await Connect(ConnectionStatus.NeedsSignIn);
        var made = new List<string>();

        var feeds = Feeds(made).For(Settings(WithPointer), [], Scrub());

        Assert.True((await Read(Assert.Single(feeds))).IsSuccess);
        Assert.Equal("ghp_profile", Assert.Single(made));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task For_reads_with_the_profile_token_when_there_is_no_github_connection()
    {
        var made = new List<string>();

        var feeds = Feeds(made).For(Settings(WithPointer), [], Scrub());

        Assert.True((await Read(Assert.Single(feeds))).IsSuccess);
        Assert.Equal("ghp_profile", Assert.Single(made));
    }

    // #6287: the gh login's row keeps no secret, only a command: that prints the token
    [Fact, Trait("Lane", "unit")]
    public async Task For_gives_a_github_feed_for_the_connected_gh_login()
    {
        _ = (await _connections.Insert(GhRows.Row(), CancellationToken.None)).Value;

        var made = new List<string>();

        var feed = Assert.Single(Feeds(made).For(Settings("""{"sources":{"github":{"repos":["acme/api"]}}}"""), [], Scrub()));
        var askedByTheListing = _gh.Asked;

        Assert.Equal("github", feed.Source.Value);
        Assert.True((await Read(feed)).IsSuccess);
        Assert.Equal(GhRows.Token, Assert.Single(made));
        Assert.Equal((0, 1), (askedByTheListing, _gh.Asked));
    }

    // A connection's token goes only to the host it was made for: an Enterprise host reads with the profile's pointer or not at all
    [Theory, Trait("Lane", "unit")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task For_never_gives_another_host_the_connections_token(bool ghLogin)
    {
        await ConnectOne(ghLogin);
        var made = new List<string>();

        var withPointer = Assert.Single(Feeds(made).For(Settings("""{"sources":{"github":{"repos":["acme/api"],"host":"ghe.example.com","token":"keychain:aw/github"}}}"""), [], Scrub()));
        var without = Assert.Single(Feeds(made).For(Settings("""{"sources":{"github":{"repos":["acme/api"],"host":"ghe.example.com"}}}"""), [], Scrub()));

        Assert.True((await Read(withPointer)).IsSuccess);
        var refused = (await Read(without)).Error;
        Assert.Equal("ghp_profile", Assert.Single(made));
        Assert.Equal("SND-INDEX-009", refused.Code);
        Assert.Contains("ghe.example.com", refused.Message, StringComparison.Ordinal);
        Assert.Equal(0, _gh.Asked);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(true, "github.com")]
    [InlineData(true, "GitHub.COM")]
    [InlineData(false, "api.github.com")]
    public async Task For_gives_github_com_written_out_the_connections_token(bool ghLogin, string host)
    {
        await ConnectOne(ghLogin);
        var made = new List<string>();

        var feed = Assert.Single(Feeds(made).For(Settings("""{"sources":{"github":{"repos":["acme/api"],"host":"HOST"}}}""".Replace("HOST", host, StringComparison.Ordinal)), [], Scrub()));

        Assert.True((await Read(feed)).IsSuccess);
        Assert.Equal(ghLogin ? GhRows.Token : "gho_connection", Assert.Single(made));
    }

    private async Task ConnectOne(bool ghLogin)
    {
        if (ghLogin)
        {
            _ = (await _connections.Insert(GhRows.Row(), CancellationToken.None)).Value;
        }
        else
        {
            await Connect(ConnectionStatus.Connected);
        }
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
