using System.Net;
using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Api;

/// <summary>The client's concepts read: the app shows no link between concepts, so it asks for the answer without them (issue 6744).</summary>
[Lane(TestLane.Unit)]
public sealed class SindriApiClientConceptsTests
{
    private static readonly Uri _api = new("http://127.0.0.1:7410/");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_concepts_are_asked_for_without_links_on_every_page()
    {
        using var canned = new Canned(GoldenFiles.Api("context-concepts", "concept-map"));
        using var http = new HttpClient(canned, disposeHandler: false);
        var client = new SindriApiClient(http, new InMemoryHumanToken("tok-1"), TimeProvider.System);

        _ = await client.ContextConcepts(_api, new ConceptsQuery("repo"), Token);
        _ = await client.ContextConcepts(_api, new ConceptsQuery("repo", "v1:100"), Token);

        Assert.Equal(["?repo=repo&links=false", "?repo=repo&cursor=v1%3A100&links=false"], canned.Seen.Select(static u => u.Query), StringComparer.Ordinal);
    }

    private sealed class Canned(string body) : HttpMessageHandler
    {
        public List<Uri> Seen { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Seen.Add(request.RequestUri!); // why: HttpClient always sets the URI
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
