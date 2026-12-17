using System.Net;
using Aw.Connectors.Core;
using Aw.Connectors.Core.GitHub;
using Aw.Connectors.Infrastructure.GitHub;
using Aw.Connectors.Testing.GitHub;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Connectors.Tests.GitHub;

/// <summary>#5150's guard: a 403 that GitHub marks neither as SSO nor as a rate limit is still AW-CONNECTORS-007 (the token may not read), whatever its body holds.</summary>
public sealed class GitHubPlainForbiddenTests : IDisposable
{
    private const string Repo = "acme/widgets";

    private readonly FakeGitHubServer _server = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 16, 9, 0, 0, TimeSpan.Zero));

    public void Dispose() => _server.Dispose();

    private static GitHubCursor Start => GitHubCursor.From(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private GitHubClient Client()
        => new(new HttpClient(_server), new GitHubClientSettings(), new PublicResolver(), _clock);

    public static TheoryData<string> PlainBodies =>
    [
        """{"message":"Resource not accessible by personal access token","documentation_url":"https://docs.github.com/rest"}""",
        """{"message":"Must have admin rights to Repository."}""",
        "<html><body>Forbidden</body></html>",
        string.Empty,
        """{"message":42}""",
        """{"message":"\ud800"}""",   // half a character: valid JSON whose text can't be read
        """["You have exceeded a secondary rate limit"]""",
    ];

    [Theory, Trait("Lane", "unit")]
    [MemberData(nameof(PlainBodies))]
    public async Task A_403_without_the_sso_header_or_a_rate_limit_is_access_denied(string body)
    {
        _ = _server.Script(_ => new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent(body) });

        var result = await Client().Issues(Repo, Start, 100, before: null, Ct);

        Assert.True(result.IsError);
        Assert.Equal(ConnectorsErrors.AccessDenied.Code, result.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_403_whose_rate_limit_words_sit_past_the_read_cap_is_access_denied()
    {
        // the words sit 256 KiB in: the client reads a capped part of a 403's body, never all of it
        var body = "{\"message\":\"" + new string('x', 256 * 1024) + " secondary rate limit\"}";
        _ = _server.Script(_ => new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent(body) });

        var result = await Client().Issues(Repo, Start, 100, before: null, Ct);

        Assert.True(result.IsError);
        Assert.Equal(ConnectorsErrors.AccessDenied.Code, result.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_200_with_the_sso_partial_results_header_is_still_read()
    {
        _ = _server.Script(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("[]") };
            response.Headers.Add("X-GitHub-SSO", "partial-results; organizations=21955855,20582480");
            return response;
        });

        var result = await Client().Issues(Repo, Start, 100, before: null, Ct);

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value.RateLimitedUntil);
    }

    private sealed class PublicResolver : IHostResolver
    {
        public ValueTask<IReadOnlyList<IPAddress>> Resolve(string host, CancellationToken cancellationToken)
            => ValueTask.FromResult<IReadOnlyList<IPAddress>>([IPAddress.Parse("140.82.112.5")]);
    }
}
