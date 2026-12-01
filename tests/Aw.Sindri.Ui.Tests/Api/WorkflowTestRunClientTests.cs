using System.Net;
using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Api;

/// <summary>The client's test-run calls (#3200): the test route with its body, and Activate with untestedOk. The contract is the one the server builds in parallel (POST /sindri/workflows/{slug}/test).</summary>
[Lane(TestLane.Unit)]
public sealed class WorkflowTestRunClientTests
{
    private static readonly Uri _api = new("http://127.0.0.1:7410/");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TestWorkflow_posts_a_fenced_body_to_the_test_path_and_reads_the_started_run()
    {
        var canned = new Canned("""{"run":"morning-check@1:1000000000","slug":"morning-check","revision":1,"mode":"test"}""");

        var started = await Client(canned).TestWorkflow(_api, "morning-check", withModel: false, Token);

        var sent = Assert.Single(canned.Seen);
        Assert.Equal(("POST", "/sindri/workflows/morning-check/test", "{\"revision\":null,\"trigger\":null,\"triggerEvent\":null,\"pins\":null,\"withModel\":false,\"withAgents\":false}"), (sent.Method, sent.Path, sent.Body));
        Assert.Equal(("morning-check@1:1000000000", 1, "test"), (started.Value.Run, started.Value.Revision, started.Value.Mode));
    }

    [Fact]
    public async Task TestWorkflow_with_the_model_sets_withModel_and_never_withAgents()
    {
        var canned = new Canned("""{"run":"morning-check@1:1000000001","slug":"morning-check","revision":1,"mode":"test"}""");

        _ = await Client(canned).TestWorkflow(_api, "morning-check", withModel: true, Token);

        var sent = Assert.Single(canned.Seen);
        Assert.Contains("\"withModel\":true,\"withAgents\":false", sent.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TestWorkflow_answers_the_refusal_code_and_is_sent_once()
    {
        var canned = new Canned("""{"type":"about:blank","title":"SND-GRAPH-008","status":404,"detail":"no workflow 'x'","traceId":"x"}""", HttpStatusCode.NotFound);

        var started = await Client(canned).TestWorkflow(_api, "x", withModel: false, Token);

        Assert.Equal("SND-GRAPH-008", started.Error.Code);
        _ = Assert.Single(canned.Seen);
    }

    [Fact]
    public async Task ActivateUntestedWorkflow_posts_untestedOk_true_to_the_activate_path()
    {
        var canned = new Canned("""{"slug":"morning-check","revision":2,"specHash":"h"}""");

        _ = await Client(canned).ActivateUntestedWorkflow(_api, "morning-check", Token);

        var sent = Assert.Single(canned.Seen);
        Assert.Equal(("POST", "/sindri/workflows/morning-check/activate", "{\"revision\":null,\"ifLatest\":false,\"untestedOk\":true}"), (sent.Method, sent.Path, sent.Body));
    }

    private static SindriApiClient Client(HttpMessageHandler handler) => new(new HttpClient(handler), new InMemoryHumanToken("tok-1"), TimeProvider.System);

    private sealed class Canned(string body, HttpStatusCode code = HttpStatusCode.OK) : HttpMessageHandler
    {
        public List<(string Method, string Path, string Body)> Seen { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!; // why: HttpClient always sets the URI
            var sent = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Seen.Add((request.Method.Method, uri.AbsolutePath, sent));
            return new HttpResponseMessage(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}
