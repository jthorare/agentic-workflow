using System.Net;
using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Infrastructure.Connections.GitHub;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Connections;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Connections;

/// <summary>A card names its GitHub issue as '#6288', 'GH-6288' or 'owner/name#6288' (issue 6813); all three ask GitHub, and a tracker key does not.</summary>
[Trait("Lane", "unit")]
public sealed class GitHubClosedIssueKeyTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("#6288")]
    [InlineData("GH-6288")]
    [InlineData("acme/api#6288")]
    public async Task A_closed_issue_is_seen_under_every_GitHub_key(string key)
    {
        var store = new InMemoryConnectionStore();
        _ = (await store.Insert(GhRows.Row(), Token)).Value;
        using var handler = new Closed();
        using var http = new HttpClient(handler);
        var reader = new GitHubClosedIssueReader(store, http, new ConnectionCredentials(store, new FakeConnectionSecrets(), new FakeSecretWriter(), new GhRows.Commands(signedIn: true)), new FakeTimeProvider());

        var closed = (await reader.Closed([new BoardIssueRef(key, "acme/api")], Token)).Value;

        Assert.Contains(key, closed);
        Assert.Equal("https://api.github.com/repos/acme/api/issues/6288", handler.Asked);
    }

    [Fact]
    public async Task Two_spellings_of_one_issue_are_one_request_and_both_closed()
    {
        var store = new InMemoryConnectionStore();
        _ = (await store.Insert(GhRows.Row(), Token)).Value;
        using var handler = new Closed();
        using var http = new HttpClient(handler);
        var reader = new GitHubClosedIssueReader(store, http, new ConnectionCredentials(store, new FakeConnectionSecrets(), new FakeSecretWriter(), new GhRows.Commands(signedIn: true)), new FakeTimeProvider());

        var closed = (await reader.Closed([new BoardIssueRef("#6288", "acme/api"), new BoardIssueRef("GH-6288", "acme/api")], Token)).Value;

        Assert.Equal(["#6288", "GH-6288"], closed.Order(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.Equal(1, handler.Requests);
    }

    [Fact]
    public async Task Every_GitHub_key_goes_to_GitHub_and_not_to_Linear()
    {
        var github = new Recording();
        var index = new ContextClosedIssueIndex(new NoProfile(), engine: null!, github);

        _ = await index.Closed([new BoardIssueRef("#6288", "acme/api"), new BoardIssueRef("acme/web#7", "acme/api"), new BoardIssueRef("GH-1", "acme/api"), new BoardIssueRef("ENG-12", "acme/api")], Token);

        Assert.Equal(["#6288", "acme/web#7", "GH-1"], github.Asked, StringComparer.Ordinal);
    }

    private sealed class Closed : HttpMessageHandler
    {
        public string? Asked { get; private set; }

        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked = request.RequestUri!.ToString();
            Requests++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"state":"closed"}""") });
        }
    }

    private sealed class Recording : IGitHubIssueStateReader
    {
        public List<string> Asked { get; } = [];

        public ValueTask<Result<IReadOnlySet<string>>> Closed(IReadOnlyList<BoardIssueRef> issues, CancellationToken cancellationToken)
        {
            Asked.AddRange(issues.Select(static i => i.Key));
            return ValueTask.FromResult(Results.Success<IReadOnlySet<string>>(new HashSet<string>(StringComparer.Ordinal)));
        }
    }

    private sealed class NoProfile : IApprovedProfile
    {
        public ValueTask<Result<LoadedProfile?>> Latest(CancellationToken cancellationToken) => ValueTask.FromResult<Result<LoadedProfile?>>(Results.Success<LoadedProfile?>(value: null));
    }
}
