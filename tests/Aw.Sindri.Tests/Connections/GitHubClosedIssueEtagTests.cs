using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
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
