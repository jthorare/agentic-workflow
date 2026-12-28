using System.Net;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.ContextCalls;
using Aw.Sindri.Tests.LinearIssues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.Search;

/// <summary>'GET /sindri/search' through the real host (issue 6088): it answers, and a session gets other people's text inside the untrusted fence.</summary>
[Lane(TestLane.Integration)]
public sealed class SearchRouteTests
{
    private const string Fenced = "<untrusted source=\"sindri:search\">";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_session_reads_the_titles_fenced()
    {
        await using var host = await Seeded();

        var answer = await host.Http.Ask(Get("/sindri/search?q=eng-12", ItemScenarios.Session("demo")));

        Assert.True(answer.Status == HttpStatusCode.OK, answer.Body);
        using var body = JsonDocument.Parse(answer.Body);
        var issue = body.RootElement.GetProperty("issues")[0];
        Assert.Equal(("ENG-12", Fenced + "Title of ENG-12</untrusted>"), (issue.GetProperty("key").GetString(), issue.GetProperty("title").GetString()));
    }

    [Fact]
    public async Task A_person_who_asks_for_the_fence_gets_it()
    {
        await using var host = await Seeded();

        var answer = await host.Http.Ask(Get("/sindri/search?q=eng-12&fence=1", Human(host.Token.Value)));

        Assert.True(answer.Status == HttpStatusCode.OK, answer.Body);
        using var body = JsonDocument.Parse(answer.Body);
        Assert.Equal(Fenced + "Title of ENG-12</untrusted>", body.RootElement.GetProperty("issues")[0].GetProperty("title").GetString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("elsewhere")]
    public async Task A_session_outside_a_profile_repo_is_refused(string? repo)
    {
        await using var host = await Seeded();
        (string Name, string Value)[] headers = [(SindriHeaders.Caller, "session"), (SindriHeaders.Client, "cli")];

        var answer = await host.Http.Ask(Get("/sindri/search?q=eng-12", repo is null ? headers : [.. headers, (SindriHeaders.Repo, repo)]));

        Assert.True(answer.Status == HttpStatusCode.BadRequest, answer.Body);
        Assert.Contains("SND-CLI-003", answer.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_tool_over_the_mcp_route_answers_fenced()
    {
        await using var host = await Seeded();
        await using var mcp = await McpSession.Open(host, "demo", Token);

        var result = await mcp.Call("work_search", """{"query":"eng-12"}""", Token);

        Assert.NotEqual(true, result.IsError);
        Assert.Equal(Fenced + "Title of ENG-12</untrusted>", result.StructuredContent!.Value.GetProperty("issues")[0].GetProperty("title").GetString());
    }

    [Fact]
    public async Task The_tool_without_a_repo_header_is_refused_not_answered_empty()
    {
        await using var host = await Seeded();
        await using var mcp = await McpSession.Open(host, repo: null, Token);

        var result = await mcp.Call("work_search", """{"query":"eng-12"}""", Token);

        Assert.True(result.IsError);
        Assert.Contains("X-Sindri-Repo", result.StructuredContent!.Value.GetRawText(), StringComparison.Ordinal);
    }

    private static Task<GoldenHost> Seeded() => GoldenHost.Start(temporary: true, Token, profileYaml: ItemScenarios.ProfileYaml, extra: static services =>
    {
        _ = services.Replace(ServiceDescriptor.Singleton<IReviewFacts>(new FakeReviewFacts()));
        _ = services.Replace(ServiceDescriptor.Singleton<ILinearIssueFacts>(new FakeLinearIssueFacts().WithIssues(LinearIssueRows.Row("ENG-12", assignee: null))));
    });
}
