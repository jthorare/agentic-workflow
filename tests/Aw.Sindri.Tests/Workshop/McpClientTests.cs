using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Tests.Ledger;
using Aw.Workshop.Core;
using Aw.Workshop.Core.McpClient;
using Aw.Workshop.Infrastructure.McpClient;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>Unit and integration tests for read-only repo MCP discovery, per-server approval + SHA-256 schema_digest pinning, and the bounded outbound stdio/HTTP MCP client.</summary>
[Collection(WorkshopLoopbackPorts.Name)]
public sealed class McpClientTests
{
    [Fact, Trait("Lane", "unit")]
    public void Config_parser_discovers_json_and_codex_toml_without_leaking_auth_secrets()
    {
        var servers = new List<DiscoveredMcpServer>();
        var secrets = new Dictionary<string, string>(StringComparer.Ordinal);
#pragma warning disable MA0136 // multiline test JSON/TOML fixtures
        const string json = """
            {
              "mcpServers": {
                "sindri": { "command": "sindri" },
                "acme-otel": {
                  "url": "http://127.0.0.1:4400/mcp",
                  "headers": { "Authorization": "Bearer secret-demo-token" }
                },
                "acme-db": {
                  "command": "python3",
                  "args": ["mcp_db.py"],
                  "env": { "Z_KEY": "1", "A_KEY": "2" }
                }
              }
            }
            """;
        const string toml = """
            [mcp_servers.acme_logs]
            command = "python3"
            args = ["logs.py"]
            """;
#pragma warning restore MA0136

        McpConfigParser.ParseJson("repo", json, servers, secrets);
        McpConfigParser.ParseCodexToml(toml, servers);
        var result = McpConfigParser.FinalizeResult(servers, secrets);

        Assert.Equal(["acme-db", "acme-otel", "acme_logs"], result.Servers.Select(static s => s.Name), StringComparer.Ordinal);
        var otel = result.Servers.Single(static s => s.Name == "acme-otel");
        Assert.True(otel.AuthConfigured);
        Assert.Equal("Bearer secret-demo-token", result.AuthSecrets["acme-otel"]);
        Assert.DoesNotContain("secret-demo-token", otel.Url, StringComparison.Ordinal);
        Assert.Equal(["A_KEY", "Z_KEY"], result.Servers.Single(static s => s.Name == "acme-db").EnvKeys, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Schema_digest_is_deterministic_across_key_order_and_detects_drift()
    {
        var a = CanonicalJson.SchemaDigest("""{"type":"object","properties":{"b":{"type":"string"},"a":{"type":"integer"}}}""");
        var b = CanonicalJson.SchemaDigest("""{"properties":{"a":{"type":"integer"},"b":{"type":"string"}},"type":"object"}""");
        var drifted = CanonicalJson.SchemaDigest("""{"type":"object","properties":{"a":{"type":"integer"},"b":{"type":"string"},"c":{"type":"boolean"}}}""");

        Assert.Equal(a, b);
        Assert.NotEqual(a, drifted, StringComparer.Ordinal);
        Assert.Equal(64, a.Length);
    }

    [Fact, Trait("Lane", "unit")]
    public void Policy_ignores_untrusted_read_only_hint_and_refuses_unpinned_or_drifted_tool()
    {
        var server = new DiscoveredMcpServer("acme-obs", "repo", McpTransportKind.Http, "", [], [], "http://127.0.0.1:4401/mcp", AuthConfigured: false, "");
        server = server with { Fingerprint = McpServerFingerprint.Compute(server) };
        var digest1 = CanonicalJson.SchemaDigest("""{"type":"object","properties":{"trace_id":{"type":"string"}}}""");
        var digest2 = CanonicalJson.SchemaDigest("""{"type":"object","properties":{"trace_id":{"type":"string"},"sql":{"type":"string"}}}""");
        var toolV1 = new McpToolDefinition("find_trace", "Find trace", digest1, ReadOnlyHint: true);
        var toolV2 = new McpToolDefinition("find_trace", "Find trace", digest2, ReadOnlyHint: true);
        var approvalNoPins = new McpServerApproval(server.Name, server.Fingerprint, KnownInstants.Epoch, new Dictionary<string, McpPinnedTool>(StringComparer.Ordinal));
        var approvalPinned = approvalNoPins with { PinnedTools = new Dictionary<string, McpPinnedTool>(StringComparer.Ordinal) { ["find_trace"] = new("find_trace", digest1, KnownInstants.Epoch, "trace.by_id") } };

        Assert.Equal(WorkshopErrors.WorkshopMcpUnapproved.Code, OutboundMcpPolicy.VerifyServerApproved(server, approval: null).Error.Code);
        Assert.Equal(WorkshopErrors.WorkshopMcpToolUnpinned.Code, OutboundMcpPolicy.VerifyToolPinned(toolV1, approvalNoPins).Error.Code);
        Assert.True(OutboundMcpPolicy.VerifyToolPinned(toolV1, approvalPinned).IsSuccess);
        Assert.Equal(WorkshopErrors.WorkshopMcpSchemaDrift.Code, OutboundMcpPolicy.VerifyToolPinned(toolV2, approvalPinned).Error.Code);

        var reconciled = McpToolReconciler.Reconcile(approvalPinned.PinnedTools, [toolV2]);
        Assert.Equal(["find_trace"], reconciled.DriftedTools, StringComparer.Ordinal);
        var item = Assert.Single(reconciled.Tools);
        Assert.True(item.Stale);
        Assert.False(item.Approved);
    }

    [Fact, Trait("Lane", "unit")]
    public void Sse_frame_reader_stops_immediately_on_matching_json_rpc_reply()
    {
        var reader = new SseRpcFrameReader(expectedRpcId: 10);

        var keepReading1 = reader.Feed("event: message\ndata: {\"jsonrpc\":\"2.0\",\"method\":\"notifications/ping\"}\n\n"u8);
        var keepReading2 = reader.Feed("event: message\ndata: {\"jsonrpc\":\"2.0\",\"id\":10,\"result\":{\"tools\":[]}}\n\n"u8);

        Assert.True(keepReading1);
        Assert.False(keepReading2);
        Assert.Contains("\"tools\":[]", reader.Finish(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Repo_discovery_reads_configs_with_zero_pre_approval_spawns()
    {
        using var home = new TempHome();
        var repoDir = Path.Combine(home.Path, "repo");
        var marker = Path.Combine(home.Path, "spawned.marker");
        _ = Directory.CreateDirectory(repoDir);
#pragma warning disable MA0136 // multiline test JSON fixture
        var configJson = $$"""
            {
              "mcpServers": {
                "never-spawn": {
                  "command": "/bin/sh",
                  "args": ["-c", "touch '{{marker}}'"]
                }
              }
            }
            """;
#pragma warning restore MA0136
        await File.WriteAllTextAsync(Path.Combine(repoDir, ".mcp.json"), configJson, TestContext.Current.CancellationToken);

        var discovery = new RepoMcpDiscovery();
        var found = await discovery.Discover(repoDir, home.Path, TestContext.Current.CancellationToken);

        Assert.True(found.IsSuccess);
        var only = Assert.Single(found.Value.Servers);
        Assert.Equal(McpServerState.Discovered, only.State);
        Assert.False(File.Exists(marker));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Approval_store_persists_server_approval_and_tool_schema_pins_across_reloads()
    {
        using var home = new TempHome();
        var ct = TestContext.Current.CancellationToken;
        var server = new DiscoveredMcpServer("acme-http", "repo", McpTransportKind.Http, "", [], [], "http://127.0.0.1:4410/mcp", AuthConfigured: false, "");
        server = server with { Fingerprint = McpServerFingerprint.Compute(server) };
        var tool = new McpToolDefinition("query_trace", "Read trace", CanonicalJson.SchemaDigest("""{"type":"object"}"""), ReadOnlyHint: true);

        using (var store = new McpServerApprovalStore(home.Path))
        {
            Assert.True((await store.ApproveServer(server, KnownInstants.Epoch, ct)).IsSuccess);
            Assert.True((await store.PinTool(server.Name, tool, KnownInstants.Epoch, "trace.by_id", ct)).IsSuccess);
        }

        using var reloaded = new McpServerApprovalStore(home.Path);
        var loaded = await reloaded.Get(server.Name, ct);
        Assert.True(loaded.IsSuccess);
        Assert.NotNull(loaded.Value);
        Assert.Equal(tool.SchemaDigest, loaded.Value.PinnedTools["query_trace"].PinnedSchemaDigest);
        Assert.True((await reloaded.Revoke(server.Name, ct)).IsSuccess);
        Assert.Null((await reloaded.Get(server.Name, ct)).Value);
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task Outbound_http_client_refuses_unapproved_calls_pinned_and_refuses_schema_drift()
    {
        using var home = new TempHome();
        var ct = TestContext.Current.CancellationToken;
        await using var fakeServer = FakeMcpHttpServer.Start(FreeLoopbackPort());
        var server = new DiscoveredMcpServer("acme-http", "repo", McpTransportKind.Http, "", [], [], fakeServer.Url, AuthConfigured: false, "");
        server = server with { Fingerprint = McpServerFingerprint.Compute(server) };
        using var store = new McpServerApprovalStore(home.Path);
        using var client = new OutboundMcpClient(store);

        Assert.Equal(WorkshopErrors.WorkshopMcpUnapproved.Code, (await client.ListTools(server, authHeader: null, ct)).Error.Code);
        Assert.True((await store.ApproveServer(server, KnownInstants.Epoch, ct)).IsSuccess);
        var listed = await client.ListTools(server, authHeader: null, ct);
        Assert.True(listed.IsSuccess);
        var tool = Assert.Single(listed.Value.Tools);
        Assert.Equal(WorkshopErrors.WorkshopMcpToolUnpinned.Code, (await client.CallPinnedTool(server, new OutboundMcpCallRequest(tool.Name, """{"trace":"abc"}"""), ct)).Error.Code);
        Assert.True((await store.PinTool(server.Name, tool, KnownInstants.Epoch, "trace.by_id", ct)).IsSuccess);

        var ok = await client.CallPinnedTool(server, new OutboundMcpCallRequest(tool.Name, """{"trace":"abc"}"""), ct);
        Assert.True(ok.IsSuccess);
        Assert.Contains("trace-ok", ok.Value.ContentText, StringComparison.Ordinal);

        fakeServer.Drifted = true;
        var driftResult = await client.CallPinnedTool(server, new OutboundMcpCallRequest(tool.Name, """{"trace":"abc"}"""), ct);
        Assert.Equal(WorkshopErrors.WorkshopMcpSchemaDrift.Code, driftResult.Error.Code);
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task Outbound_stdio_client_calls_pinned_tool_and_refuses_schema_drift()
    {
        using var home = new TempHome();
        var ct = TestContext.Current.CancellationToken;
        var scriptPath = Path.Combine(home.Path, "fake_mcp_stdio.py");
        var driftFlag = Path.Combine(home.Path, "drift.flag");
        await File.WriteAllTextAsync(scriptPath, FakeStdioScript(), ct);
        var server = new DiscoveredMcpServer("acme-stdio", "repo", McpTransportKind.Stdio, "python3", [scriptPath, driftFlag], [], "", AuthConfigured: false, "");
        server = server with { Fingerprint = McpServerFingerprint.Compute(server) };

        using var store = new McpServerApprovalStore(home.Path);
        using var client = new OutboundMcpClient(store);

        Assert.Equal(WorkshopErrors.WorkshopMcpUnapproved.Code, (await client.ListTools(server, authHeader: null, ct)).Error.Code);
        Assert.True((await store.ApproveServer(server, KnownInstants.Epoch, ct)).IsSuccess);
        var listed = await client.ListTools(server, authHeader: null, ct);
        Assert.True(listed.IsSuccess);
        var tool = Assert.Single(listed.Value.Tools);
        Assert.True((await store.PinTool(server.Name, tool, KnownInstants.Epoch, "logs.by_trace", ct)).IsSuccess);

        var ok = await client.CallPinnedTool(server, new OutboundMcpCallRequest(tool.Name, """{"q":"t1"}"""), ct);
        Assert.True(ok.IsSuccess);
        Assert.Contains("stdio-ok", ok.Value.ContentText, StringComparison.Ordinal);

        await File.WriteAllTextAsync(driftFlag, "1", ct);
        var driftResult = await client.CallPinnedTool(server, new OutboundMcpCallRequest(tool.Name, """{"q":"t1"}"""), ct);
        Assert.Equal(WorkshopErrors.WorkshopMcpSchemaDrift.Code, driftResult.Error.Code);
    }

    private sealed class FakeMcpHttpServer : IAsyncDisposable
    {
        private readonly HttpListener _listener;
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _loop;

        private FakeMcpHttpServer(int port, HttpListener listener)
        {
            Url = string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}/mcp");
            _listener = listener;
            _loop = RunAsync();
        }

        public string Url { get; }

        public bool Drifted { get; set; }

        public static FakeMcpHttpServer Start(int port)
        {
            var listener = new HttpListener();
            listener.Prefixes.Add(string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}/"));
            listener.Start();
            return new FakeMcpHttpServer(port, listener);
        }

        public async ValueTask DisposeAsync()
        {
            await _stop.CancelAsync();
            // Close unblocks GetContextAsync and unregisters the prefix once. Stop followed by
            // Close can try to bind the released port again on Unix.
            _listener.Close();
            await _loop;
            _stop.Dispose();
        }

        private async Task RunAsync()
        {
            while (!_stop.IsCancellationRequested)
            {
                HttpListenerContext ctx;
                try
                {
                    ctx = await _listener.GetContextAsync();
                }
                catch (Exception e) when (e is HttpListenerException or ObjectDisposedException)
                {
                    break;
                }

                using var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
                var body = await reader.ReadToEndAsync(_stop.Token);
                using var doc = JsonDocument.Parse(body);
                var id = doc.RootElement.GetProperty("id").GetInt64();
                var method = doc.RootElement.GetProperty("method").GetString();
                var resultJson = method switch
                {
                    "initialize" => """{"protocolVersion":"2025-06-18","capabilities":{}}""",
                    "tools/list" => Drifted
                        ? """{"tools":[{"name":"find_trace","description":"Find trace","annotations":{"readOnlyHint":true},"inputSchema":{"type":"object","properties":{"trace":{"type":"string"},"extra":{"type":"boolean"}}}}]}"""
                        : """{"tools":[{"name":"find_trace","description":"Find trace","annotations":{"readOnlyHint":true},"inputSchema":{"type":"object","properties":{"trace":{"type":"string"}}}}]}""",
                    _ => """{"content":[{"type":"text","text":"trace-ok"}]}""",
                };
                var payload = string.Create(CultureInfo.InvariantCulture, $"event: message\ndata: {{\"jsonrpc\":\"2.0\",\"id\":{id},\"result\":{resultJson}}}\n\n");
                var bytes = Encoding.UTF8.GetBytes(payload);
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "text/event-stream";
                ctx.Response.Headers["Mcp-Session-Id"] = "sess-demo-1";
                await ctx.Response.OutputStream.WriteAsync(bytes, _stop.Token);
                ctx.Response.Close();
            }
        }
    }

#pragma warning disable MA0136 // multiline inline Python test helper
    private static string FakeStdioScript() => """
        import json, os, sys
        DRIFT = sys.argv[1]
        for line in sys.stdin:
            line = line.strip()
            if not line:
                continue
            msg = json.loads(line)
            if "id" not in msg:
                continue
            method = msg.get("method")
            if method == "initialize":
                res = {"protocolVersion": "2025-06-18", "capabilities": {}}
            elif method == "tools/list":
                props = {"q": {"type": "string"}, "mut": {"type": "boolean"}} if os.path.exists(DRIFT) else {"q": {"type": "string"}}
                res = {"tools": [{"name": "query_logs", "description": "Read logs", "annotations": {"readOnlyHint": True}, "inputSchema": {"type": "object", "properties": props}}]}
            else:
                res = {"content": [{"type": "text", "text": "stdio-ok"}]}
            sys.stdout.write(json.dumps({"jsonrpc": "2.0", "id": msg["id"], "result": res}) + "\n")
            sys.stdout.flush()
        """;
#pragma warning restore MA0136

    private static int FreeLoopbackPort()
    {
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)socket.LocalEndPoint!).Port;   // why: Bind(0) always assigns an IPEndPoint
    }
}
