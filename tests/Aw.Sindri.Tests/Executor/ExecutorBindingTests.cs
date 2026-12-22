using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Aw.Sindri.Host.Executor;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Aw.Sindri.Tests.Executor;

public sealed class ExecutorBindingTests
{
    [Fact, Trait("Lane", "unit")]
    public void A_grant_names_its_sessions_repo_until_it_expires_or_the_session_ends()
    {
        var clock = new FakeTimeProvider();
        var sessions = new ExecutorSessions(clock);
        var session = new ExecutorSession("/work/one", "one");

        var issued = sessions.Authorize(session);
        Assert.Equal("one", sessions.RepoOf(issued));

        clock.Advance(TimeSpan.FromMinutes(6));
        Assert.Null(sessions.RepoOf(issued));

        var renewed = sessions.Authorize(session);
        sessions.Close(session);
        Assert.Null(sessions.RepoOf(renewed));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_call_carries_the_bound_repo_and_one_naming_another_repo_never_leaves()
    {
        var sent = new List<string>();
        using var client = new HttpClient(new Upstream(sent));
        var mcp = new ExecutorMcp(client, 1);

        var own = await mcp.Handle(Call("""{"repo":"one"}"""), "one", TestContext.Current.CancellationToken);
        var other = await mcp.Handle(Call("""{"repo":"two"}"""), "one", TestContext.Current.CancellationToken);

        Assert.Equal(["one"], sent);
        Assert.Equal(7, own!["id"]!.GetValue<int>());
        Assert.True(other!["result"]!["isError"]!.GetValue<bool>());
    }

    private static JsonObject Call(string arguments) => (JsonObject)JsonNode.Parse(
        """{"jsonrpc":"2.0","id":7,"method":"tools/call","params":{"name":"call","arguments":{"name":"sindri_queue","arguments":""" + arguments + "}}}")!;

    private sealed class Upstream(List<string> sent) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            sent.Add(string.Join(',', request.Headers.GetValues("X-Sindri-Repo")));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"jsonrpc":"2.0","id":1,"result":{"content":[]}}""", Encoding.UTF8, "application/json"),
            });
        }
    }
}
