using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Infrastructure.Connections.GitHub;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Connections;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Connections;

/// <summary>The issue reader asks GitHub with the ETag of the answer it holds (#7044): GitHub doesn't count its "not changed".</summary>
[Lane(TestLane.Unit)]
public sealed class GitHubClosedIssueEtagTests
{
    private static readonly BoardIssueRef[] _issue = [new("GH-7", "acme/api")];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<GitHubClosedIssueReader> Reader(HttpClient http)
    {
        var store = new InMemoryConnectionStore();
        _ = (await store.Insert(GhRows.Row(), Token)).Value;
        return new GitHubClosedIssueReader(store, http, new ConnectionCredentials(store, new FakeConnectionSecrets(), new FakeSecretWriter(), new GhRows.Commands(signedIn: true)), new FakeTimeProvider());
    }

    [Fact]
    public async Task An_unchanged_issue_is_read_from_the_kept_answer_and_a_changed_one_at_once()
    {
        using var github = new Issue { State = "open" };
        using var http = new HttpClient(github);
        var reader = await Reader(http);

        Assert.Empty((await reader.Closed(_issue, Token)).Value);
        Assert.Empty((await reader.Closed(_issue, Token)).Value);
        github.State = "closed";
        Assert.Equal("GH-7", Assert.Single((await reader.Closed(_issue, Token)).Value));
        Assert.Equal("GH-7", Assert.Single((await reader.Closed(_issue, Token)).Value));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.NotModified, HttpStatusCode.OK, HttpStatusCode.NotModified], github.Answers);
    }

    [Fact]
    public async Task The_issues_of_fifty_cards_cost_no_counted_request_while_nothing_changes()
    {
        using var github = new Issue { State = "open" };
        using var http = new HttpClient(github);
        var reader = await Reader(http);
        BoardIssueRef[] issues = [.. Enumerable.Range(1, 50).Select(static n => new BoardIssueRef(string.Create(CultureInfo.InvariantCulture, $"GH-{n}"), "acme/api"))];

        _ = await reader.Closed(issues, Token);
        _ = await reader.Closed(issues, Token);

        Assert.Equal((50, 50), (github.Answers.Count(static a => a == HttpStatusCode.OK), github.Answers.Count(static a => a == HttpStatusCode.NotModified)));
    }

    [Fact]
    public async Task An_issue_that_can_no_longer_be_read_is_unknown_and_not_closed()
    {
        using var github = new Issue { State = "closed" };
        using var http = new HttpClient(github);
        var reader = await Reader(http);

        Assert.Equal("GH-7", Assert.Single((await reader.Closed(_issue, Token)).Value));
        github.State = null;

        Assert.Empty((await reader.Closed(_issue, Token)).Value);
    }

    [Fact]
    public async Task Who_may_write_is_never_read_from_a_kept_answer()
    {
        using var github = new Permission();
        using var http = new HttpClient(github);
        var reader = await Reader(http);

        Assert.Equal(IssueBodyStatus.Read, (await reader.Body(_issue[0], Token)).Status);
        Assert.Equal(IssueBodyStatus.Read, (await reader.Body(_issue[0], Token)).Status);

        Assert.Equal([false, false], github.Conditional);
    }

    // an issue text by a writer, whose permission answer always has the same ETag
    private sealed class Permission : HttpMessageHandler
    {
        internal List<bool> Conditional { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Post)
            {
                return Task.FromResult(Json("{\"data\":{\"repository\":{\"issue\":{\"body\":\"text\",\"author\":{\"__typename\":\"User\",\"login\":\"writer\"}}}}}"));
            }

            Assert.EndsWith("/collaborators/writer/permission", request.RequestUri!.AbsolutePath, StringComparison.Ordinal);
            Conditional.Add(request.Headers.IfNoneMatch.Count > 0);
            var response = Conditional[^1] ? new HttpResponseMessage(HttpStatusCode.NotModified) : Json("{\"permission\":\"write\"}");
            response.Headers.ETag = new EntityTagHeaderValue("\"p\"");
            return Task.FromResult(response);
        }

        private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }

    // one issue with an ETag, or a 404 when it has no state
    private sealed class Issue : HttpMessageHandler
    {
        internal string? State { get; set; }

        internal List<HttpStatusCode> Answers { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var tag = new EntityTagHeaderValue($"\"{State}\"");
            var status = State is null ? HttpStatusCode.NotFound : request.Headers.IfNoneMatch.Contains(tag) ? HttpStatusCode.NotModified : HttpStatusCode.OK;
            lock (Answers)   // why: the reader asks for several issues at once
            {
                Answers.Add(status);
            }

            var response = new HttpResponseMessage(status);
            if (status == HttpStatusCode.OK)
            {
                response.Headers.ETag = tag;
                response.Content = new StringContent($"{{\"state\":\"{State}\"}}", Encoding.UTF8, "application/json");
            }

            return Task.FromResult(response);
        }
    }
}
