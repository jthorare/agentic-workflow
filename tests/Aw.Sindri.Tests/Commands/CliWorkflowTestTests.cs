using Aw.Sindri.Client;
using Aw.Sindri.Cli.Commands;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Features.GetWorkflowRun;
using Aw.Sindri.Features.TestWorkflow;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Commands;

/// <summary>
/// 'sindri wf test &lt;slug&gt; [--revision &lt;n&gt;] [--payload JSON] [--with-model] [--with-agents] [--json]' (Workflows page spec §8; #3198): starts a test through POST /sindri/workflows/{slug}/test,
/// follows the run until it ends and exits 0 when it passed, 3 when it ran and failed, 1 when Sindri is not running and 2 when the test was refused or the arguments are wrong.
/// </summary>
public sealed class CliWorkflowTestTests : IDisposable
{
    private static readonly FakeControlPlaneProbe _up = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("drift-check");
    private static readonly WorkflowRunId _run = WorkflowRunId.Of(_slug, 2, 1_000_000_000);
    private static readonly DateTimeOffset _at = new(2026, 11, 14, 8, 40, 0, TimeSpan.Zero);

    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string Body<T>(T value) => Encoding.UTF8.GetString(AwJson.Serialize(value, SliceHarness.Json));

    private static string Started() => Body(new TestWorkflowResponse(_run, _slug, 2, "test"));

    private static string Ended(string status, string? error = null) =>
        Body(new GetWorkflowRunResponse(_run, _slug, 2, status, JsonNode.Parse("{\"kind\":\"manual\"}"), Outputs: null, error, ItemId: null, _at, status == "running" ? null : _at.AddSeconds(1), [], new RunTokens(Used: 0, Budget: null)) { Mode = "test" });

    private Task<int> Run(string[] args, Api api)
    {
        var client = new ControlPlaneClient(_up, SliceHarness.Json,
            CallerHeaders.For(new AgentSession(Terminal: true, Prover: false), InMemoryHumanTokenStore.WithToken(), _ => ValueTask.FromResult((Core.Ids.RepoName?)null)), handler: api);
        return WfTestCommand.Run(args, new WorkflowDesk(client, TextReader.Null, _ => Task.FromResult((Error?)null)), new Output(_out, _error, SliceHarness.Json), Token, poll: TimeSpan.Zero);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_test_that_passes_exits_0_and_says_so()
    {
        var api = new Api(Started(), Ended("succeeded"));

        var code = await Run(["drift-check"], api);

        Assert.Equal(0, code);
        Assert.Equal("/sindri/workflows/drift-check/test", api.Paths[0]);
        Assert.Equal("passed drift-check@2:1000000000\n", _out.ToString().ReplaceLineEndings("\n"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_test_that_runs_and_fails_exits_3_with_the_error()
    {
        var api = new Api(Started(), Ended("failed", "node 'agent' failed"));

        var code = await Run(["drift-check"], api);

        Assert.Equal(3, code);
        Assert.Equal("failed drift-check@2:1000000000: node 'agent' failed\n", _out.ToString().ReplaceLineEndings("\n"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_verb_follows_the_run_until_it_ends()
    {
        var api = new Api(Started(), Ended("running"), Ended("running"), Ended("succeeded"));

        var code = await Run(["drift-check"], api);

        Assert.Equal(0, code);
        Assert.Equal(["/sindri/workflows/drift-check/test", "/sindri/workflow-runs/drift-check@2:1000000000", "/sindri/workflow-runs/drift-check@2:1000000000", "/sindri/workflow-runs/drift-check@2:1000000000"], api.Paths);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_flags_go_in_the_body()
    {
        var api = new Api(Started(), Ended("succeeded"));

        _ = await Run(["drift-check", "--revision", "2", "--payload", "{\"pr\":7}", "--with-model", "--with-agents"], api);

        var sent = JsonNode.Parse(api.Sent!)!;
        Assert.Equal(2, sent["revision"]!.GetValue<int>());
        Assert.Equal(7, sent["trigger"]!["pr"]!.GetValue<int>());
        Assert.True(sent["withModel"]!.GetValue<bool>());
        Assert.True(sent["withAgents"]!.GetValue<bool>());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Without_flags_the_test_is_fenced()
    {
        var api = new Api(Started(), Ended("succeeded"));

        _ = await Run(["drift-check"], api);

        var sent = JsonNode.Parse(api.Sent!)!;
        Assert.Null(sent["revision"]);
        Assert.Null(sent["trigger"]);
        Assert.False(sent["withModel"]!.GetValue<bool>());
        Assert.False(sent["withAgents"]!.GetValue<bool>());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Json_prints_the_run_that_ended()
    {
        var api = new Api(Started(), Ended("succeeded"));

        var code = await Run(["drift-check", "--json"], api);

        Assert.Equal(0, code);
        var printed = JsonNode.Parse(_out.ToString())!;
        Assert.Equal("succeeded", printed["status"]!.GetValue<string>());
        Assert.Equal("test", printed["mode"]!.GetValue<string>());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_refusal_exits_2_and_prints_its_code()
    {
        var api = new Api(HttpStatusCode.Forbidden, "{\"type\":\"about:blank\",\"title\":\"SND-AUTH-002\",\"status\":403,\"detail\":\"a session can run the fenced test only\"}");

        var code = await Run(["drift-check", "--with-agents"], api);

        Assert.Equal(2, code);
        Assert.StartsWith("SND-AUTH-002 ", _error.ToString(), StringComparison.Ordinal);
        _ = Assert.Single(api.Paths);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("--revision", "0")]
    [InlineData("--revision", "two")]
    [InlineData("--payload", "")]
    public async Task Bad_arguments_exit_2_and_call_nothing(string flag, string value)
    {
        var api = new Api(Started());

        string[] args = value.Length == 0 ? ["drift-check", flag] : ["drift-check", flag, value];
        var code = await Run(args, api);

        Assert.Equal(2, code);
        Assert.Empty(api.Paths);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_missing_slug_exits_2()
    {
        var api = new Api(Started());

        var code = await Run(["--with-model"], api);

        Assert.Equal(2, code);
        Assert.Empty(api.Paths);
    }

    private sealed class Api : HttpMessageHandler
    {
        private readonly Queue<(HttpStatusCode Status, string Body)> _answers = new();
        private (HttpStatusCode Status, string Body) _last;

        public Api(params string[] bodies)
        {
            foreach (var body in bodies)
            {
                _answers.Enqueue((HttpStatusCode.OK, body));
            }
        }

        public Api(HttpStatusCode status, string body)
        {
            _answers.Enqueue((status, body));
        }

        public List<string> Paths { get; } = [];

        public string? Sent { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Paths.Add(Uri.UnescapeDataString(request.RequestUri?.AbsolutePath ?? ""));   // why: the verb escapes the run id (@ and : in drift-check@2:...); the asserts read it plain
            if (request.Content is not null)
            {
                Sent = await request.Content.ReadAsStringAsync(cancellationToken);
            }

            _last = _answers.Count > 0 ? _answers.Dequeue() : _last;
            return new HttpResponseMessage(_last.Status) { Content = new StringContent(_last.Body, Encoding.UTF8, (int)_last.Status >= 400 ? "application/problem+json" : "application/json") };
        }
    }
}
