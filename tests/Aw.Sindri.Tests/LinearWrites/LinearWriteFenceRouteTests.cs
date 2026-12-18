using System.Net;
using System.Text.Json;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.Callers;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.LinearWrites;

/// <summary>What the Linear issue writes answer a session (#4980): the text other people typed in Linear is inside the untrusted fence, as it is on the session's reads, so 'sindri linear edit|comment|reply --json' prints none of it plain. The owner's answer is plain.</summary>
public sealed class LinearWriteFenceRouteTests
{
    private const string Fence = "<untrusted source=\"sindri:linear\">";

    [Theory(Timeout = 30_000), Trait("Lane", "integration")]
    [InlineData("linear-change", HttpStatusCode.OK, "issue.title,issue.description,issue.state.name,issue.assignee.name,issue.project.name")]
    [InlineData("linear-comment", HttpStatusCode.OK, "comment.body,comment.author.name")]
    [InlineData("linear-create", HttpStatusCode.Created, "issue.title,issue.state.name")]
    public async Task A_session_reads_the_answers_Linear_text_fenced_and_the_owner_plain(string slug, HttpStatusCode status, string paths)
    {
        var ct = TestContext.Current.CancellationToken;

        var (sessionStatus, sessionBody, sessionLocation) = await Answer(slug, "session", ct);
        var (ownerStatus, ownerBody, ownerLocation) = await Answer(slug, "applied", ct);

        Assert.Equal((status, status), (sessionStatus, ownerStatus));
        Assert.Equal(ownerLocation, sessionLocation);
        foreach (var path in paths.Split(','))
        {
            var plain = Text(ownerBody, path);
            Assert.DoesNotContain("<untrusted", plain, StringComparison.Ordinal);
            Assert.Equal($"{Fence}{plain}</untrusted>", Text(sessionBody, path));
        }
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task A_session_reads_the_conflicts_Linear_text_fenced_and_the_owner_plain()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await LinearWriteScenarios.Start("linear-change", "conflict", ct);
        await ViewScenarios.Approve(host, ct);
        await ViewScenarios.CatchUp(host, ct);

        var owner = await host.Http.Ask(Post(Change, OldTitleAndState, ItemScenarios.Human(host)));
        var session = await host.Http.Ask(Post(Change, OldTitleAndState, ItemScenarios.Session("demo")));

        Assert.Equal((HttpStatusCode.Conflict, HttpStatusCode.Conflict), (owner.Status, session.Status));
        Assert.DoesNotContain("<untrusted", owner.Body, StringComparison.Ordinal);
        foreach (var path in new[] { "issue.title", "issue.description", "issue.state.name" })
        {
            Assert.Equal($"{Fence}{Text(owner.Body, path)}</untrusted>", Text(session.Body, path));
        }

        Assert.Equal($"{Fence}{Linear(owner.Body, "title")}</untrusted>", Linear(session.Body, "title"));
        Assert.Equal(Linear(owner.Body, "stateId"), Linear(session.Body, "stateId"));   // an id is not text: plain, as in the issue
        Assert.Equal("SND-LINEAR-409", Text(session.Body, "title"));
    }

    private const string Change = "/sindri/linear/issues/ENG-12/change";

    private const string OldTitleAndState = """{"opened":{"title":"Retry budget","stateId":"00000000-0000-4000-8000-000000000052"},"set":{"title":"Retry budget, capped","stateId":"00000000-0000-4000-8000-000000000053"}}""";

    // what the 409 says Linear holds in one differing field
    private static string Linear(string body, string field)
    {
        using var document = JsonDocument.Parse(body);
        return document.RootElement.GetProperty("fields").EnumerateArray().Single(f => string.Equals(f.GetProperty("field").GetString(), field, StringComparison.Ordinal)).GetProperty("linear").GetString()!;   // why: a title and a state id are strings
    }

    private static async Task<(HttpStatusCode Status, string Body, string? Location)> Answer(string slug, string scenario, CancellationToken ct)
    {
        await using var host = await LinearWriteScenarios.Start(slug, scenario, ct);
        await ViewScenarios.Approve(host, ct);
        await ViewScenarios.CatchUp(host, ct);
        var caller = scenario == "session" ? ItemScenarios.Session("demo") : ItemScenarios.Human(host);
        using var request = LinearWriteScenarios.Request(slug, scenario, caller);
        using var response = await host.Http.SendAsync(request, ct);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(ct), response.Headers.Location?.OriginalString);
    }

    private static string Text(string body, string path)
    {
        using var document = JsonDocument.Parse(body);
        return path.Split('.').Aggregate(document.RootElement, static (at, name) => at.GetProperty(name)).GetString()!;   // why: every path these rows name is a string in the answer
    }
}
