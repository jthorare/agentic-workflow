using Aw.Sindri.Client;
using Aw.Sindri.Cli.Commands;
using Aw.Sindri.Cli.Mcp;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Aw.Kernel.Testing;
using Aw.Sindri.Host.Mcp;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Mcp;

/// <summary>'sindri gateway stdio' (Executor MCP layer, PR 3): forwarding, the reconnect backoff, the call deadline and tools/list_changed.</summary>
[Lane(TestLane.Unit)]
public sealed class McpGatewayBridgeTests
{
    // The deadline and the cap are far away: a busy computer that is late with a try must not turn an expected answer into SND-GW-002.
    private static readonly McpGatewayOptions _fast = new(TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(40), TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(40), TimeSpan.FromSeconds(30));
    private static readonly McpGatewayOptions _givesUp = _fast with { CallDeadline = TimeSpan.FromMilliseconds(600) };   // for the tests that wait for the deadline to pass
    private static readonly Uri _base = new("http://127.0.0.1:7480/");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void Stdio_accepts_a_repo_and_surface_and_listens_for_termination()
    {
        Assert.True(Interrupt.Streams(["gateway", "stdio", "--repo", "alpha"]));
        Assert.False(Interrupt.Streams(["gateway", "token"]));
        Assert.True(GatewayVerbs.Parse(["--surface", "compact", "--repo", "alpha"], out var repo, out var surface));
        Assert.Equal(("alpha", "compact"), (repo, surface));
        Assert.True(GatewayVerbs.Parse(["--surface", "full"], out _, out _));
        Assert.False(GatewayVerbs.Parse(["--surface", "other"], out _, out _));
        Assert.False(GatewayVerbs.Parse(["--repo", "--surface"], out _, out _));
        Assert.False(GatewayVerbs.Parse(["--repo", "alpha", "--repo", "beta"], out _, out _));
    }

    [Fact]
    public async Task A_request_is_forwarded_with_the_repo_header_and_its_reply_is_written_as_one_line()
    {
        var server = new FakeSindri { Reply = static _ => Json("""{"jsonrpc":"2.0","id":7,"result":{"tools":[]}}""") };
        var (output, code) = await RunOnce(server, """{"jsonrpc":"2.0","id":7,"method":"tools/list"}""");

        Assert.Equal(0, code);
        var reply = JsonNode.Parse(Assert.Single(Lines(output)))!;
        Assert.Equal(7, (int)reply["id"]!);
        var seen = Assert.Single(server.Requests);
        Assert.Equal("alpha", seen.Repo);
        Assert.Equal("/sindri/mcp", seen.Path);
    }

    [Fact]
    public async Task Initialize_advertises_that_the_tool_list_can_change()
    {
        var server = new FakeSindri { Reply = static _ => Json("""{"jsonrpc":"2.0","id":1,"result":{"protocolVersion":"2025-03-26","capabilities":{"tools":{}}}}""") };
        var (output, _) = await RunOnce(server, """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{}}""");

        var reply = JsonNode.Parse(Lines(output)[0])!;
        Assert.True((bool)reply["result"]!["capabilities"]!["tools"]!["listChanged"]!);
    }

    [Fact]
    public async Task An_event_stream_reply_is_read_from_its_data_frame()
    {
        var server = new FakeSindri { Reply = static _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("event: message\ndata: {\"jsonrpc\":\"2.0\",\"id\":3,\"result\":{\"ok\":true}}\n\n", Encoding.UTF8, "text/event-stream") } };
        var (output, _) = await RunOnce(server, """{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{}}""");

        Assert.True((bool)JsonNode.Parse(Lines(output)[0])!["result"]!["ok"]!);
    }

    [Fact]
    public async Task A_down_Sindri_is_retried_and_the_client_hears_list_changed_once_it_is_back()
    {
        var calls = 0;
        var server = new FakeSindri { Reply = _ => Interlocked.Increment(ref calls) <= 3 ? throw new HttpRequestException(HttpRequestError.ConnectionError, "refused") : Json("""{"jsonrpc":"2.0","id":9,"result":{"content":[]}}""") };
        var (output, _) = await RunOnce(server, """{"jsonrpc":"2.0","id":9,"method":"tools/call","params":{}}""", expectNotification: true);

        var lines = Lines(output);
        var reply = JsonNode.Parse(lines[0])!;
        Assert.Equal(9, (int)reply["id"]!);
        Assert.NotNull(reply["result"]);   // SND-GW-002 has the same id
        Assert.Equal("notifications/tools/list_changed", (string)JsonNode.Parse(lines[1])!["method"]!);
    }

    [Fact]
    public async Task A_Sindri_that_stays_down_past_the_deadline_gets_the_client_error_32001()
    {
        var server = new FakeSindri { Reply = static _ => throw new HttpRequestException(HttpRequestError.ConnectionError, "refused") };
        var (output, _) = await RunOnce(server, """{"jsonrpc":"2.0","id":"abc","method":"tools/call","params":{}}""", options: _givesUp);

        var reply = JsonNode.Parse(Assert.Single(Lines(output)))!;
        Assert.Equal("abc", (string)reply["id"]!);
        Assert.Equal(-32001, (int)reply["error"]!["code"]!);
        Assert.Contains("SND-GW-002", (string)reply["error"]!["message"]!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_control_plane_endpoint_counts_as_down()
    {
        var server = new FakeSindri { Reply = static _ => Json("{}") };
        var (output, _) = await RunOnce(server, """{"jsonrpc":"2.0","id":1,"method":"tools/list"}""", endpoint: false, options: _givesUp);

        Assert.Equal(-32001, (int)JsonNode.Parse(Assert.Single(Lines(output)))!["error"]!["code"]!);
        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task A_line_that_is_not_json_gets_a_parse_error_and_the_bridge_goes_on()
    {
        var server = new FakeSindri { Reply = static _ => Json("""{"jsonrpc":"2.0","id":2,"result":{}}""") };
        var (output, _) = await RunOnce(server, "not json", """{"jsonrpc":"2.0","id":2,"method":"ping"}""");

        var lines = Lines(output);
        Assert.Equal(-32700, (int)JsonNode.Parse(lines[0])!["error"]!["code"]!);
        Assert.Equal(2, (int)JsonNode.Parse(lines[1])!["id"]!);
    }

    [Fact]
    public async Task A_changed_tool_list_is_announced_after_the_client_initialized()
    {
        var tools = "[]";
        var server = new FakeSindri { Reply = r => Json(r.Method == "initialize" ? """{"jsonrpc":"2.0","id":1,"result":{"capabilities":{}}}""" : """{"jsonrpc":"2.0","id":"x","result":{"tools":""" + tools + "}}") };
        var input = new ChannelReader();
        using var output = new SharedWriter();
        var bridge = Bridge(server);
        var run = bridge.Run(input, output, Token);

        input.Send("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{}}""");
        await Eventually(() => Lines(output.ToString()).Length >= 1);
        // The polls run one after the other: at the third, the bridge holds the first list and has compared it once.
        await Eventually(() => server.Requests.Where(static r => r.Method == "tools/list").Skip(2).Any());
        Assert.DoesNotContain("list_changed", output.ToString(), StringComparison.Ordinal);
        tools = """[{"name":"toolkit_new"}]""";
        await Eventually(() => output.ToString().Contains("notifications/tools/list_changed", StringComparison.Ordinal));

        input.Complete();
        Assert.Equal(0, await run);
        bridge.Dispose();
    }

    [Theory]
    [InlineData("pr_wait", null, 25)]
    [InlineData("workflow_wait", null, 25)]
    [InlineData("workflow_wait", 300, 25)]
    [InlineData("pr_wait", 5, 5)]
    [InlineData("workflow_wait", 601, 601)]
    [InlineData("workflow_call", null, 25)]
    [InlineData("workflow_call", 240, 25)]
    [InlineData("workflow_call", 241, 241)]
    [InlineData("workflow_call", 10, 10)]
    [InlineData("mate_ask", null, 25)]
    [InlineData("mate_ask", 0, 0)]
    [InlineData("mate_ask", 120, 25)]
    [InlineData("another_tool", 60, 60)]
    public async Task Wait_tools_can_return_timed_out_before_the_gateway_deadline(string tool, int? timeout, int expected)
    {
        var server = new FakeSindri { Reply = static _ => Json("""{"jsonrpc":"2.0","id":1,"result":{}}""") };
        var arguments = new JsonObject();
        if (timeout.HasValue || tool == "workflow_wait")
        {
            // Exercise both an omitted timeout and the explicit null accepted by McpArguments.
            arguments[tool == "workflow_call" ? "waitSeconds" : "timeoutSeconds"] = timeout;
        }

        var request = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = 1,
            ["method"] = "tools/call",
            ["params"] = new JsonObject { ["name"] = tool, ["arguments"] = arguments },
        };
        _ = await RunOnce(server, request.ToJsonString());
        Assert.Equal(expected, Assert.Single(server.Requests).TimeoutSeconds);
    }

    [Fact]
    public async Task The_first_snapshot_refreshes_a_listing_that_preceded_subscription()
    {
        var snapshot = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var server = new FakeSindri
        {
            Catalog = snapshot.Task.WaitAsync,
            Reply = static r => Json(r.Method == "initialize" ? """{"jsonrpc":"2.0","id":1,"result":{"capabilities":{}}}""" : """{"jsonrpc":"2.0","id":2,"result":{"tools":[]}}"""),
        };
        using var bridge = Bridge(server, options: _fast with { Clock = new FakeTimeProvider() });
        await using var session = new GatewaySession(bridge, Token);
        session.Input.Send("""{"jsonrpc":"2.0","id":1,"method":"initialize"}""");
        await Eventually(() => Lines(session.Output.ToString()).Length == 1);
        session.Input.Send("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""");
        await Eventually(() => Lines(session.Output.ToString()).Length == 2);
        snapshot.SetResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("data: {\"revision\":1,\"reason\":\"boot\"}\n\n", Encoding.UTF8, "text/event-stream") });
        await Eventually(() => session.Output.ToString().Contains("notifications/tools/list_changed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_full_gateway_rejects_excess_calls_and_still_reads_eof()
    {
        var server = new FakeSindri { Delay = Timeout.InfiniteTimeSpan };
        using var bridge = Bridge(server);
        await using var session = new GatewaySession(bridge, Token);
        for (var id = 1; id <= 33; id++)
        {
            session.Input.Send(string.Create(CultureInfo.InvariantCulture, $"{{\"jsonrpc\":\"2.0\",\"id\":{id},\"method\":\"tools/call\"}}"));
        }

        session.Input.Send("{");
        session.Input.Send("""{"jsonrpc":"2.0","id":33,"id":34,"method":"ping"}""");
        session.Input.Send("""{"jsonrpc":"2.0","id":34,"method":123}""");
        session.Input.Send("""{"jsonrpc":"2.0","id":35,"method":{}}""");
        session.Input.Send("""{"jsonrpc":"2.0","id":36,"method":[]}""");
        session.Input.Send("""{"jsonrpc":"2.0","id":37,"method":null}""");
        session.Input.Send("""{"jsonrpc":"2.0","id":38,"result":{}}""");
        await Eventually(() => server.Requests.Count == 32);
        session.Input.Complete();
        Assert.Equal(0, await session.Run.WaitAsync(TimeSpan.FromSeconds(1), _fast.Clock, Token));
        var replies = Lines(session.Output.ToString());
        Assert.Equal(7, replies.Length);
        var busy = JsonNode.Parse(replies[0])!;
        Assert.Equal(-32700, (int)JsonNode.Parse(replies[1])!["error"]!["code"]!);
        Assert.Equal(-32700, (int)JsonNode.Parse(replies[2])!["error"]!["code"]!);
        for (var i = 3; i < replies.Length; i++)
        {
            var invalid = JsonNode.Parse(replies[i])!;
            Assert.Equal(i + 31, (int)invalid["id"]!);
            Assert.Equal(-32600, (int)invalid["error"]!["code"]!);
        }

        Assert.Equal(33, (int)busy["id"]!);
        Assert.Equal(-32000, (int)busy["error"]!["code"]!);
        Assert.Equal(32, server.Requests.Count);
    }

    [Fact]
    public async Task Polling_an_older_host_announces_recovery_even_if_its_tools_are_unchanged()
    {
        var attempts = 0;
        var server = new FakeSindri
        {
            Catalog = _ => Task.FromResult(new HttpResponseMessage(Interlocked.Increment(ref attempts) == 2 ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.NotFound)),
            Reply = static r => Json(r.Method == "initialize" ? """{"jsonrpc":"2.0","id":1,"result":{"capabilities":{}}}""" : """{"jsonrpc":"2.0","id":"gw-poll","result":{"tools":[]}}"""),
        };
        using var bridge = Bridge(server);
        await using var session = new GatewaySession(bridge, Token);
        session.Input.Send("""{"jsonrpc":"2.0","id":1,"method":"initialize"}""");
        await Eventually(() => Volatile.Read(ref attempts) >= 5);
        _ = Assert.Single(Lines(session.Output.ToString()), static line => line.Contains("notifications/tools/list_changed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_method_that_is_not_a_string_is_answered_not_left_hanging()
    {
        var server = new FakeSindri { Reply = static _ => Json("{}") };
        var (output, _) = await RunOnce(server, """{"jsonrpc":"2.0","id":4,"method":5}""");

        var reply = JsonNode.Parse(Assert.Single(Lines(output)))!;
        Assert.Equal(4, (int)reply["id"]!);
        Assert.Equal(-32600, (int)reply["error"]!["code"]!);
        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task A_body_that_is_not_a_reply_is_an_error_frame_with_the_gateway_code()
    {
        var server = new FakeSindri { Reply = static _ => Json("<html>nope</html>") };
        var (output, _) = await RunOnce(server, """{"jsonrpc":"2.0","id":6,"method":"tools/list"}""");

        var reply = JsonNode.Parse(Assert.Single(Lines(output)))!;
        Assert.Equal(-32603, (int)reply["error"]!["code"]!);
        Assert.StartsWith("SND-GW-003", (string)reply["error"]!["message"]!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_tool_call_that_got_a_500_is_not_sent_again_but_a_listing_is()
    {
        var calls = 0;
        var server = new FakeSindri { Reply = _ => Interlocked.Increment(ref calls) <= 1 ? new HttpResponseMessage(HttpStatusCode.InternalServerError) : Json("""{"jsonrpc":"2.0","id":1,"result":{}}""") };
        var (output, _) = await RunOnce(server, """{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{}}""");

        Assert.Equal(1, Volatile.Read(ref calls));
        Assert.Contains("SND-GW-002", output, StringComparison.Ordinal);

        calls = 0;
        var (listed, _) = await RunOnce(server, """{"jsonrpc":"2.0","id":1,"method":"tools/list"}""");

        Assert.Equal(2, Volatile.Read(ref calls));
        Assert.DoesNotContain("SND-GW-002", listed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_tool_call_that_runs_longer_than_the_try_cap_is_waited_for()
    {
        var options = new McpGatewayOptions(TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(40), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(50));
        var server = new FakeSindri { Delay = TimeSpan.FromMilliseconds(250), Reply = static _ => Json("""{"jsonrpc":"2.0","id":5,"result":{"content":[]}}""") };
        var (output, _) = await RunOnce(server, """{"jsonrpc":"2.0","id":5,"method":"tools/call","params":{}}""", options: options);

        var reply = JsonNode.Parse(Assert.Single(Lines(output)))!;
        Assert.NotNull(reply["result"]);   // not cancelled at the 50 ms try cap and not reported as an outage
        _ = Assert.Single(server.Requests);
    }

    [Fact]
    public async Task An_unexpected_failure_still_answers_a_request_that_has_an_id()
    {
        var output = new StringWriter();
        using var bridge = new McpGatewayBridge(_ => throw new InvalidOperationException("boom"), new FakeSindri(), _fast, new Dictionary<string, string>(StringComparer.Ordinal), TextWriter.Null);

        _ = await bridge.Run(new StringReader("""{"jsonrpc":"2.0","id":11,"method":"tools/list"}""" + "\n"), output, Token);

        var reply = JsonNode.Parse(Assert.Single(Lines(output.ToString())))!;
        Assert.Equal(11, (int)reply["id"]!);
        Assert.Equal(-32603, (int)reply["error"]!["code"]!);
    }

    [Fact]
    public async Task The_output_of_a_running_bridge_can_be_read_while_it_is_written()
    {
        using var output = new SharedWriter();
        var line = new string('x', 100);
        var writing = Task.Run(
            async () =>
            {
                for (var i = 0; i < 20_000; i++)
                {
                    await output.WriteLineAsync(line);
                }
            },
            Token);

        do
        {
            _ = output.ToString();
        }
        while (!writing.IsCompleted);

        await writing;
        Assert.Equal(20_000, Lines(output.ToString()).Length);
    }

    [Fact]
    public async Task Closing_stdin_cancels_a_hung_call_and_joins_the_watcher()
    {
        var server = new FakeSindri { Delay = TimeSpan.FromSeconds(10) };
        using var bridge = Bridge(server);
        await using var session = new GatewaySession(bridge, Token);
        session.Input.Send("""{"jsonrpc":"2.0","id":5,"method":"tools/call"}""");
        await Eventually(() => server.Requests.Count > 0);
        session.Input.Complete();
        Assert.Equal(0, await session.Run.WaitAsync(TimeSpan.FromSeconds(1), _fast.Clock, Token));
    }

    [Fact]
    public async Task A_hung_tool_call_is_cut_off_at_the_total_deadline_without_replay()
    {
        var clock = new FakeTimeProvider();
        var server = new FakeSindri { Delay = Timeout.InfiniteTimeSpan };
        using var bridge = Bridge(server, options: McpGatewayOptions.Default with { Clock = clock });
        await using var session = new GatewaySession(bridge, Token);
        session.Input.Send("""{"jsonrpc":"2.0","id":5,"method":"tools/call"}""");
        await Eventually(() => server.Requests.Count > 0);
        clock.Advance(TimeSpan.FromSeconds(30));
        await Eventually(() => session.Output.ToString().Contains('\n', StringComparison.Ordinal));
        session.Input.Complete();
        Assert.Equal(0, await session.Run);
        Assert.Contains("SND-GW-002", session.Output.ToString(), StringComparison.Ordinal);
        _ = Assert.Single(server.Requests);
    }

    [Fact]
    public async Task Transient_errors_and_a_bad_upstream_frame_keep_diagnostics_off_stdout()
    {
        var calls = 0;
        var server = new FakeSindri
        {
            Reply = _ => Interlocked.Increment(ref calls) switch
            {
                1 => throw new HttpRequestException(HttpRequestError.ConnectionError, "refused"),
                2 => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable),
                _ => Json("""{"jsonrpc":"2.0","id":99,"result":{}}"""),
            },
        };
        using var log = new StringWriter();
        using var bridge = new McpGatewayBridge(_ => ValueTask.FromResult<Uri?>(_base), server, _fast, new Dictionary<string, string>(StringComparer.Ordinal), log);
        await using var session = new GatewaySession(bridge, Token);
        session.Input.Send("""{"jsonrpc":"2.0","id":7,"method":"tools/call"}""");
        await Eventually(() => session.Output.ToString().AsSpan().Count('\n') == 2);
        session.Input.Complete();
        Assert.Equal(0, await session.Run);
        Assert.Contains("HttpRequestException", log.ToString(), StringComparison.Ordinal);
        Assert.All(Lines(session.Output.ToString()), static line => Assert.Equal("2.0", (string?)JsonNode.Parse(line)!["jsonrpc"]));
        Assert.Equal(7, (int)JsonNode.Parse(Lines(session.Output.ToString())[0])!["id"]!);
        Assert.Contains("SND-GW-003", session.Output.ToString(), StringComparison.Ordinal);
    }

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static string[] Lines(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries);

    private static McpGatewayBridge Bridge(FakeSindri server, bool endpoint = true, McpGatewayOptions? options = null) =>
        new(_ => ValueTask.FromResult(endpoint ? _base : null), server, options ?? _fast, new Dictionary<string, string>(StringComparer.Ordinal) { ["X-Sindri-Repo"] = "alpha" }, TextWriter.Null);

    private static async Task<(string Output, int Code)> RunOnce(FakeSindri server, string first, string? second = null, bool endpoint = true, McpGatewayOptions? options = null, bool expectNotification = false)
    {
        using var bridge = Bridge(server, endpoint, options);
        await using var session = new GatewaySession(bridge, Token);
        session.Input.Send(first);
        if (second is not null)
        {
            session.Input.Send(second);
        }

        await Eventually(() => session.Output.ToString().AsSpan().Count('\n') >= (second is null && !expectNotification ? 1 : 2));
        session.Input.Complete();
        var code = await session.Run;
        return (session.Output.ToString(), code);
    }

    private static async Task Eventually(Func<bool> done)
    {
        for (var i = 0; i < 500 && !done(); i++)
        {
            await Task.Delay(20, Token);
        }

        Assert.True(done(), "the bridge did not reach the expected output in 10 s");
    }

    // The bridge writes from its own threads while a test reads, which a StringWriter can't take. TextWriter's other writes all end in these two.
    internal sealed class SharedWriter : TextWriter
    {
        private readonly Lock _lock = new();
        private readonly StringBuilder _text = new();

        public override Encoding Encoding => Encoding.Unicode;

        public override void Write(char value)
        {
            lock (_lock)
            {
                _ = _text.Append(value);
            }
        }

        public override void Write(char[] buffer, int index, int count)
        {
            lock (_lock)
            {
                _ = _text.Append(buffer, index, count);
            }
        }

        public override string ToString()
        {
            lock (_lock)
            {
                return _text.ToString();
            }
        }
    }

    private sealed record Seen(string Path, string? Repo, string Method, int? TimeoutSeconds);

    private sealed class FakeSindri : HttpMessageHandler
    {
        private readonly List<Seen> _requests = [];

        public Func<CancellationToken, Task<HttpResponseMessage>> Catalog { get; init; } = static _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));

        public TimeSpan Delay { get; init; }

        public Func<Seen, HttpResponseMessage> Reply { get; init; } = static _ => new HttpResponseMessage(HttpStatusCode.Accepted);

        public IReadOnlyList<Seen> Requests { get { lock (_requests) { return [.. _requests]; } } }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Get)
            {
                return await Catalog(cancellationToken);
            }

            var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!;   // why: the bridge always sends a JSON body
            var waitKey = (string?)body["params"]?["name"] == "workflow_call" ? "waitSeconds" : "timeoutSeconds";
            var seen = new Seen(request.RequestUri!.AbsolutePath, request.Headers.TryGetValues("X-Sindri-Repo", out var repo) ? repo.Single() : null, (string)body["method"]!, (int?)body["params"]?["arguments"]?[waitKey]);
            lock (_requests)
            {
                _requests.Add(seen);
            }

            if (Delay != TimeSpan.Zero)
            {
                await Task.Delay(Delay, _fast.Clock, cancellationToken);   // a slow tool: the try's cancellation ends it
            }

            return Reply(seen);
        }
    }

    internal sealed class GatewaySession : IAsyncDisposable
    {
        internal GatewaySession(McpGatewayBridge bridge, CancellationToken cancellationToken)
        {
            Run = bridge.Run(Input, Output, cancellationToken);
        }

        internal ChannelReader Input { get; } = new();

        internal SharedWriter Output { get; } = new();

        internal Task<int> Run { get; }

        public async ValueTask DisposeAsync()
        {
            Input.Complete();
            _ = await Run;
            Input.Dispose();
            await Output.DisposeAsync();
        }
    }

    internal sealed class ChannelReader : TextReader
    {
        private readonly Channel<string> _lines = Channel.CreateUnbounded<string>();

        public void Send(string line) => _lines.Writer.TryWrite(line);

        public void Complete() => _lines.Writer.TryComplete();

        public override async ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken) =>
            await _lines.Reader.WaitToReadAsync(cancellationToken) ? await _lines.Reader.ReadAsync(cancellationToken) : null;
    }
}
