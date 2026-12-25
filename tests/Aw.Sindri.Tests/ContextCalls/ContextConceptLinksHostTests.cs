using System.Net;
using System.Text.Json;
using Aw.Context.Testing.Fixtures;
using Aw.Sindri.Tests.ApiGoldens;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ContextCalls;

/// <summary>GET /sindri/context/concepts?links=, through the route and the service on the concept map (issue 6744).</summary>
public sealed class ContextConceptLinksHostTests : IDisposable
{
    private readonly MapTabsRepo _repo = MapTabsRepo.Build();

    public void Dispose() => _repo.Dispose();

    private static async Task<JsonDocument> Concepts(GoldenHost host, string query)
    {
        var answer = await host.Http.Ask(Get("/sindri/context/concepts" + query, Human(host.Token.Value)));
        Assert.Equal(HttpStatusCode.OK, answer.Status);
        return JsonDocument.Parse(answer.Body);
    }

    private static int Count(JsonDocument body, string name) => body.RootElement.GetProperty(name).GetArrayLength();

    [Fact(Timeout = 120_000), Trait("Lane", "integration")]
    public async Task Links_false_answers_the_same_concepts_with_no_link_and_the_default_keeps_them()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await ContextHosts.Approved(_repo.Path, sessions: true, ct, extra: null, MapTabsRepo.Repo);
        await ContextMapApiTests.Import(host, ConceptMapFile.Write(host.Home));

        using var without = await Concepts(host, "?links=false");
        using var unsaid = await Concepts(host, string.Empty);

        Assert.Equal(0, Count(without, "links"));
        Assert.NotEqual(0, Count(unsaid, "links"));
        Assert.Equal(Count(unsaid, "concepts"), Count(without, "concepts"));
    }
}
