using System.Net;
using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Api;

/// <summary>The client's two workflow writes (PR 17 part 2a): method, path (the run id escaped as one segment), body, the parsed answer, the refusal's code, and one request per call.</summary>
[Lane(TestLane.Unit)]
public sealed class WorkflowWritesClientTests
{
    private static readonly Uri _api = new("http://127.0.0.1:7410/");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task StartWorkflowRun_posts_a_null_payload_to_the_runs_path_and_reads_the_answer()
    {
        var canned = new Canned("""{"run":"morning-check@1:4","status":"queued","reason":"busy"}""");

        var started = await Client(canned).StartWorkflowRun(_api, "morning-check", Token);

        var sent = Assert.Single(canned.Seen);
        Assert.Equal(("POST", "/sindri/workflows/morning-check/runs", "{\"payload\":null}"), (sent.Method, sent.Path, sent.Body));
        Assert.Equal(("morning-check@1:4", "queued", "busy"), (started.Value.Run, started.Value.Status, started.Value.Reason));
    }

    [Fact]
    public async Task StartWorkflowRun_with_payload_posts_the_json_payload_to_the_runs_path()
    {
        var canned = new Canned("""{"run":"stage-design@1:2","status":"started","reason":null}""");
        const string payload = """{"cardId":"crd_1","title":"Ship quick actions"}""";

        var started = await Client(canned).StartWorkflowRun(_api, "stage-design", payload, Token);

        var sent = Assert.Single(canned.Seen);
        Assert.Equal("POST", sent.Method);
        Assert.Equal("/sindri/workflows/stage-design/runs", sent.Path);
        using var doc = System.Text.Json.JsonDocument.Parse(sent.Body);
        Assert.Equal(payload, doc.RootElement.GetProperty("payload").GetString());
        Assert.Equal(("stage-design@1:2", "started"), (started.Value.Run, started.Value.Status));
    }

    [Fact]
    public async Task StartWorkflowRevisionRun_posts_the_revision_to_the_runs_path()
    {
        var canned = new Canned("""{"run":"morning-check@2:1","status":"started","reason":null}""");

        var started = await Client(canned).StartWorkflowRevisionRun(_api, "morning-check", 2, payloadJson: null, Token);

        var sent = Assert.Single(canned.Seen);
        Assert.Equal(("POST", "/sindri/workflows/morning-check/runs", "{\"payload\":null,\"revision\":2}"), (sent.Method, sent.Path, sent.Body));
        Assert.Equal("morning-check@2:1", started.Value.Run);
    }

    [Fact]
    public async Task StartWorkflowRun_answers_the_refusal_code_and_is_sent_once()
    {
        var canned = new Canned("""{"type":"about:blank","title":"SND-GRAPH-105","status":409,"detail":"'morning-check' has no active revision; activate one first","traceId":"x"}""", HttpStatusCode.Conflict);

        var started = await Client(canned).StartWorkflowRun(_api, "morning-check", Token);

        Assert.Equal("SND-GRAPH-105", started.Error.Code);
        _ = Assert.Single(canned.Seen);
    }

    [Theory]
    [InlineData(false, """{"fromNode":"build","continue":false}""")]
    [InlineData(true, """{"fromNode":"build","continue":true}""")]
    public async Task RerunWorkflowRun_posts_the_step_and_whether_to_continue_it(bool carryOn, string body)
    {
        var canned = new Canned("""{"run":"morning-check@1:4","status":"started","source":"morning-check@1:3","restored":[],"rerun":["build"]}""");

        var started = await Client(canned).RerunWorkflowRun(_api, "morning-check@1:3", "build", carryOn, Token);

        var sent = Assert.Single(canned.Seen);
        Assert.Equal(("POST", body), (sent.Method, sent.Body));
        Assert.Equal("morning-check@1:4", started.Value.Run);
    }

    [Fact]
    public async Task CancelWorkflowRun_posts_to_the_cancel_path_with_the_run_id_as_one_segment()
    {
        var canned = new Canned("""{"run":"morning-check@1:3"}""");

        var cancelled = await Client(canned).CancelWorkflowRun(_api, "morning-check@1:3", Token);

        var sent = Assert.Single(canned.Seen);
        Assert.Equal("POST", sent.Method);
        Assert.Equal("/sindri/workflow-runs/morning-check@1:3/cancel", Uri.UnescapeDataString(sent.Path));
        Assert.Equal("morning-check@1:3", cancelled.Value.Run);
    }

    [Fact]
    public async Task CancelWorkflowRun_answers_already_ended_by_its_code()
    {
        var canned = new Canned("""{"type":"about:blank","title":"SND-GRAPH-107","status":409,"detail":"the run already ended","traceId":"x"}""", HttpStatusCode.Conflict);

        var cancelled = await Client(canned).CancelWorkflowRun(_api, "morning-check@1:1", Token);

        Assert.Equal("SND-GRAPH-107", cancelled.Error.Code);
    }

    [Fact]
    public async Task ValidateWorkflow_posts_the_slug_and_the_revision_to_validate()
    {
        var canned = new Canned("""{"passed":true,"hash":null,"findings":[]}""");

        var validated = await Client(canned).ValidateWorkflow(_api, "morning-check", 1, Token);

        var sent = Assert.Single(canned.Seen);
        Assert.Equal(("POST", "/sindri/workflows/validate", "{\"slug\":\"morning-check\",\"revision\":1,\"spec\":null}"), (sent.Method, sent.Path, sent.Body));
        Assert.True(validated.Value.Passed);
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
