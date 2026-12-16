using System.Net;
using System.Text.Json;
using Aw.Sindri.Tests.ApiGoldens;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.LinearIssues;

/// <summary>GET /sindri/linear/issues/{key}?fence=1 (the CLI with no terminal on stdout): the owner's answer has its Linear text inside the untrusted fence, as a session's always has; without it the owner reads it plain.</summary>
public sealed class GetLinearIssueFenceRouteTests
{
    private const string Fence = "<untrusted source=\"sindri:linear\">";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string Text(string body, string member)
    {
        using var document = JsonDocument.Parse(body);
        return document.RootElement.GetProperty(member).GetString()!;   // why: both members are strings in every answer of this route
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task The_owner_reads_the_issue_fenced_only_when_the_request_says_fence_1()
    {
        await using var host = await LinearIssueScenarios.Start("linear-issue", "full", Token);
        await ViewScenarios.Approve(host, Token);
        await ViewScenarios.CatchUp(host, Token);
        var human = ItemScenarios.Human(host);

        var plain = await host.Http.Ask(Get("/sindri/linear/issues/ENG-12", human));
        var piped = await host.Http.Ask(Get("/sindri/linear/issues/ENG-12?fence=1", human));
        var session = await host.Http.Ask(Get("/sindri/linear/issues/ENG-12", ItemScenarios.Session("demo")));

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (plain.Status, piped.Status));
        Assert.Equal("Retry budget for the sync worker", Text(plain.Body, "title"));
        Assert.DoesNotContain(Fence, Text(plain.Body, "description"), StringComparison.Ordinal);
        Assert.Equal(Fence + "Retry budget for the sync worker</untrusted>", Text(piped.Body, "title"));
        Assert.StartsWith(Fence, Text(piped.Body, "description"), StringComparison.Ordinal);
        Assert.Equal(session.Body, piped.Body);   // the same fence a session gets
    }
}
