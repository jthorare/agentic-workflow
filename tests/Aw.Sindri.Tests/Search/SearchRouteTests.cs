using System.Net;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.ApiGoldens;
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

    private static Task<GoldenHost> Seeded() => GoldenHost.Start(temporary: true, Token, extra: static services =>
    {
        _ = services.Replace(ServiceDescriptor.Singleton<IReviewFacts>(new FakeReviewFacts()));
        _ = services.Replace(ServiceDescriptor.Singleton<ILinearIssueFacts>(new FakeLinearIssueFacts().WithIssues(LinearIssueRows.Row("ENG-12", assignee: null))));
    });
}
