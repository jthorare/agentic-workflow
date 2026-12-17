using System.Net;
using System.Text.Json;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.Callers;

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

        var (sessionStatus, sessionBody) = await Answer(slug, "session", ct);
        var (ownerStatus, ownerBody) = await Answer(slug, "applied", ct);

        Assert.Equal((status, status), (sessionStatus, ownerStatus));
        foreach (var path in paths.Split(','))
        {
            var plain = Text(ownerBody, path);
            Assert.DoesNotContain("<untrusted", plain, StringComparison.Ordinal);
            Assert.Equal($"{Fence}{plain}</untrusted>", Text(sessionBody, path));
        }
    }

    private static async Task<(HttpStatusCode Status, string Body)> Answer(string slug, string scenario, CancellationToken ct)
    {
        await using var host = await LinearWriteScenarios.Start(slug, scenario, ct);
        await ViewScenarios.Approve(host, ct);
        await ViewScenarios.CatchUp(host, ct);
        var caller = scenario == "session" ? ItemScenarios.Session("demo") : ItemScenarios.Human(host);
        var answer = await host.Http.Ask(LinearWriteScenarios.Request(slug, scenario, caller));
        return (answer.Status, answer.Body);
    }

    private static string Text(string body, string path)
    {
        using var document = JsonDocument.Parse(body);
        return path.Split('.').Aggregate(document.RootElement, static (at, name) => at.GetProperty(name)).GetString()!;   // why: every path these rows name is a string in the answer
    }
}
