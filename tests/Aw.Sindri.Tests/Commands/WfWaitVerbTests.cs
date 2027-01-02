using Aw.Sindri.Client;
using Aw.Sindri.Cli.Commands;
using System.Net;
using System.Text;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Features.GetWorkflowRun;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Commands;

/// <summary>'sindri wf wait' (issue 6379): prints the question or the end, and rides out a Sindri restart instead of failing.</summary>
[Lane(TestLane.Unit)]
public sealed class WfWaitVerbTests : IDisposable
{
    private static readonly FakeControlPlaneProbe _up = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));
    private static readonly WorkflowRunId _run = WorkflowRunId.From("sum@1:2");

    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private WfWaitVerb Verb(Api api) => new(
        new ControlPlaneClient(_up, SliceHarness.Json,
            CallerHeaders.For(new AgentSession(Terminal: true, Prover: false), InMemoryHumanTokenStore.WithToken(), _ => ValueTask.FromResult((Core.Ids.RepoName?)null)), handler: api),
        new Output(_out, _error, SliceHarness.Json), TimeSpan.FromMilliseconds(20));

    private static string Asked() => Encoding.UTF8.GetString(AwJson.Serialize(
        new WaitForWorkflowRunResponse(_run, "waiting", [new WaitedQuestion(_run, NodeId.From("signoff"), Item: null, 42, "Ship?", ["yes", "no"], Observed: null, Recommended: null, FreeText: false)],
            Outputs: null, Error: null, TimedOut: false, "question", 3), SliceHarness.Json));

    private static string Pending() => Encoding.UTF8.GetString(AwJson.Serialize(
        WaitForWorkflowRunResponse.CallAgain(_run, WaitForWorkflowRunResponse.Timeout, 1), SliceHarness.Json));

    [Fact]
    public async Task A_question_prints_how_to_answer_and_how_to_wait_again()
    {
        var api = new Api(Asked());

        var code = await Verb(api).Run(["sum@1:2", "--timeout", "2m", "--after", "7"], Token);

        Assert.Equal((0, "/sindri/workflow-runs/sum%401%3A2/wait", "?timeoutSeconds=1&after=7"), (code, api.Path, api.Query));
        Assert.Contains("Ship?", _out.ToString(), StringComparison.Ordinal);
        Assert.Contains("sindri answer sum@1:2/signoff", _out.ToString(), StringComparison.Ordinal);
        Assert.Contains("--after 42", _out.ToString(), StringComparison.Ordinal);
    }

    // #6358: a run answered "stop" ends as succeeded; the waiting session must read that nothing was built
    [Fact]
    public async Task An_ended_run_prints_how_it_says_it_ended()
    {
        var stopped = new WaitForWorkflowRunResponse(_run, "succeeded", [], Outputs: null, Error: null, TimedOut: false, "ended", 3) { Outcome = new RunOutcome("stopped", "Nothing was built.", "person") };
        var api = new Api(Encoding.UTF8.GetString(AwJson.Serialize(stopped, SliceHarness.Json)));

        var code = await Verb(api).Run(["sum@1:2"], Token);

        Assert.Equal(0, code);
        Assert.Equal("sum@1:2  succeeded\noutcome: stopped (said by person)  Nothing was built.\n", _out.ToString().ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task A_dropped_connection_is_waited_out()
    {
        var api = new Api(Pending(), null, Asked());

        var code = await Verb(api).Run(["sum@1:2"], Token);

        Assert.Equal((0, 3, string.Empty), (code, api.Calls, _error.ToString()));
        Assert.Contains("Ship?", _out.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sindri_gone_after_the_wait_began_answers_run_it_again()
    {
        var api = new Api(Pending(), null);

        var code = await Verb(api).Run(["sum@1:2", "--timeout", "1s", "--json"], Token);

        Assert.Equal((0, string.Empty), (code, _error.ToString()));
        Assert.Contains("\"timedOut\":true", _out.ToString(), StringComparison.Ordinal);
        Assert.Contains("\"reason\":\"unreachable\"", _out.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sindri_away_from_the_start_is_not_running()
    {
        var api = new Api([null]);

        var code = await Verb(api).Run(["sum@1:2"], Token);

        Assert.Equal((1, 1, string.Empty), (code, api.Calls, _out.ToString()));
        Assert.Contains(Core.SindriErrors.NotRunning.Code, _error.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--timeout", "11m")]
    [InlineData("--timeout", "soon")]
    [InlineData("--after", "x")]
    [InlineData("--every", "5s")]
    public async Task A_bad_flag_is_refused_without_a_call(string flag, string value)
    {
        var api = new Api(Asked());

        var code = await Verb(api).Run(["sum@1:2", flag, value], Token);

        Assert.Equal((2, 0), (code, api.Calls));
    }

    // each call takes the next body, the last one for ever; a null body drops the connection
    private sealed class Api(params string?[] bodies) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        public string? Path { get; private set; }

        public string? Query { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = bodies[Math.Min(Calls, bodies.Length - 1)];
            Calls++;
            Path = request.RequestUri?.AbsolutePath;
            Query = request.RequestUri?.Query;
            return body is null
                ? Task.FromException<HttpResponseMessage>(new HttpRequestException("connection reset"))
                : Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
