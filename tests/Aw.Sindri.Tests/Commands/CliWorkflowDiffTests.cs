using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Aw.Kernel.Json;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Graph.Diff;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Features.DiffWorkflow;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Commands;

/// <summary>'sindri wf diff': what changes between two saved revisions, in words or as the route's JSON; it reads the route and never starts the server (#2977).</summary>
public sealed class CliWorkflowDiffTests : IDisposable
{
    private static readonly FakeControlPlaneProbe _up = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("morning-check");

    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Text => _out.ToString().ReplaceLineEndings("\n");

    private static string Body(WorkflowRevisionDiff diff) => Encoding.UTF8.GetString(AwJson.Serialize(new DiffWorkflowResponse(_slug, 1, 2, diff), SliceHarness.Json));

    private static WorkflowRevisionDiff Changes() => new(
        [new DiffNode(NodeId.From("report"), "Send notification", "Tell the team")],
        [new DiffNode(NodeId.From("old"), "mystery", Title: null)],
        [new DiffNodeChange(NodeId.From("agent"), "Run agent", "Check the repos", [new DiffField("prompt", "What the agent should do", "Look for drift", "Look for drift and stale branches"), new DiffField("agent", "Agent", Old: null, New: "claude-code")])],
        [new Aw.Sindri.Core.Graph.GraphEdge(NodeId.From("agent"), Output: null, NodeId.From("report"))],
        [new Aw.Sindri.Core.Graph.GraphEdge(NodeId.From("start"), "true", NodeId.From("old"))]);

    private WfDiffVerb Verb(Api api) =>
        new(new ControlPlaneClient(_up, SliceHarness.Json,
            CallerHeaders.For(new AgentSession(Terminal: true, Prover: false), InMemoryHumanTokenStore.WithToken(), _ => ValueTask.FromResult((Core.Ids.RepoName?)null)), handler: api),
            new Output(_out, _error, SliceHarness.Json));

    [Fact, Trait("Lane", "unit")]
    public async Task Wf_diff_asks_the_route_for_the_two_revisions()
    {
        var api = new Api(HttpStatusCode.OK, Body(Changes()));

        var code = await Verb(api).Run(["morning-check", "--from", "1", "--to", "2"], Token);

        Assert.Equal((0, "/sindri/workflows/morning-check/diff", "?from=1&to=2"), (code, api.Path, api.Query));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Wf_diff_prints_a_line_for_each_added_removed_and_changed_step_and_edge_with_the_settings_old_to_new()
    {
        var code = await Verb(new Api(HttpStatusCode.OK, Body(Changes()))).Run(["--to", "2", "morning-check", "--from", "1"], Token);

        Assert.Equal(0, code);
        Assert.Equal(
            "morning-check  r1 -> r2\n"
            + "+ step report  Send notification  Tell the team\n"
            + "- step old  mystery\n"
            + "~ step agent  Run agent  Check the repos\n"
            + "    What the agent should do: Look for drift -> Look for drift and stale branches\n"
            + "    Agent: (none) -> claude-code\n"
            + "+ edge agent -> report\n"
            + "- edge start -> old (true)\n",
            Text);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Wf_diff_says_so_when_the_revisions_do_not_differ()
    {
        var code = await Verb(new Api(HttpStatusCode.OK, Body(new WorkflowRevisionDiff([], [], [], [], [])))).Run(["morning-check", "--from", "1", "--to", "2"], Token);

        Assert.Equal((0, "morning-check  r1 -> r2\nNo difference.\n"), (code, Text));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Wf_diff_json_prints_the_body_as_received()
    {
        var body = Body(Changes());

        var code = await Verb(new Api(HttpStatusCode.OK, body)).Run(["morning-check", "--from", "1", "--to", "2", "--json"], Token);

        Assert.Equal(0, code);
        Assert.Equal(JsonNode.Parse(body)!.ToJsonString(), JsonNode.Parse(Text)!.ToJsonString());
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("morning-check")]
    [InlineData("morning-check", "--from", "1")]
    [InlineData("morning-check", "--to", "2")]
    [InlineData("--from", "1", "--to", "2")]
    [InlineData("morning-check", "other", "--from", "1", "--to", "2")]
    [InlineData("morning-check", "--from", "--to", "2")]
    [InlineData("morning-check", "--from", "1", "--to", "2", "--revision", "3")]
    public async Task Wf_diff_needs_one_slug_and_both_revisions_and_asks_nothing_otherwise(params string[] args)
    {
        var api = new Api(HttpStatusCode.OK, "{}");

        var code = await Verb(api).Run(args, Token);

        Assert.Equal((2, 0), (code, api.Calls));
        Assert.Contains("usage: sindri wf diff <slug> --from <n> --to <m>", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Wf_diff_passes_the_servers_refusal_of_a_missing_revision_through()
    {
        var api = new Api(HttpStatusCode.NotFound, "{\"type\":\"about:blank\",\"title\":\"SND-GRAPH-008\",\"status\":404,\"detail\":\"workflow 'morning-check' has no revision 9 (its newest is 2)\"}");

        var code = await Verb(api).Run(["morning-check", "--from", "1", "--to", "9"], Token);

        Assert.Equal((2, 1), (code, api.Calls));
        Assert.StartsWith("SND-GRAPH-008 ", _error.ToString(), StringComparison.Ordinal);
    }

    private sealed class Api(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        public string? Path { get; private set; }

        public string? Query { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            Path = request.RequestUri?.AbsolutePath;
            Query = request.RequestUri?.Query;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, (int)status >= 400 ? "application/problem+json" : "application/json") });
        }
    }
}
