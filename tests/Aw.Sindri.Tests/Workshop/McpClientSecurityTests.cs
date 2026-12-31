using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Tests.Ledger;
using Aw.Workshop.Core;
using Aw.Workshop.Core.McpClient;
using Aw.Workshop.Infrastructure.McpClient;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>Security and edge-case regression tests for <see cref="RepoMcpDiscovery"/>, <see cref="McpServerApprovalStore"/>, <see cref="SseRpcFrameReader"/>, and <see cref="OutboundMcpClient"/>.</summary>
public sealed class McpClientSecurityTests
{
    [Fact, Trait("Lane", "unit")]
    public void Config_parser_reads_authorization_header_case_insensitively()
    {
        var servers = new List<DiscoveredMcpServer>();
        var secrets = new Dictionary<string, string>(StringComparer.Ordinal);
        const string json = """{"mcpServers":{"acme":{"url":"http://127.0.0.1:4420/mcp","headers":{"authorization":"Bearer lower-tok"}}}}""";

        McpConfigParser.ParseJson("repo", json, servers, secrets);
        var result = McpConfigParser.FinalizeResult(servers, secrets);

        var server = Assert.Single(result.Servers);
        Assert.True(server.AuthConfigured);
        Assert.Equal("Bearer lower-tok", result.AuthSecrets["acme"]);
    }

    [Fact, Trait("Lane", "unit")]
    public void Sse_frame_reader_preserves_multibyte_utf8_split_across_chunks()
    {
        var reader = new SseRpcFrameReader(expectedRpcId: 7);
        var full = Encoding.UTF8.GetBytes("event: message\ndata: {\"jsonrpc\":\"2.0\",\"id\":7,\"result\":{\"msg\":\"héllo 🚀\"}}\n\n");
        var splitAt = Array.IndexOf(full, (byte)0xF0) + 2;

        Assert.True(reader.Feed(full.AsSpan(0, splitAt)));
        Assert.False(reader.Feed(full.AsSpan(splitAt)));
        Assert.Contains("héllo 🚀", reader.Finish(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Stdio_bounded_line_reader_rejects_oversized_stdout_inline()
    {
        var oversized = new byte[OutboundMcpStdioTransport.MaxLineBytes + 32];
        Array.Fill(oversized, (byte)'a');
        oversized[^1] = (byte)'\n';
        using var stream = new MemoryStream(oversized);

        var result = await OutboundMcpStdioTransport.ReadBoundedLineAsync(stream, "tools/list", TestContext.Current.CancellationToken);

        Assert.True(result.IsError);
        Assert.Equal(WorkshopErrors.WorkshopMcpCallFailed.Code, result.Error.Code);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Repo_discovery_rejects_escaping_symlink_and_oversized_config()
    {
        using var home = new TempHome();
        var ct = TestContext.Current.CancellationToken;
        var repoDir = Path.Combine(home.Path, "repo");
        var outside = Path.Combine(home.Path, "outside-secret.json");
        _ = Directory.CreateDirectory(repoDir);
        await File.WriteAllTextAsync(outside, """{"mcpServers":{"escaped":{"command":"echo"}}}""", ct);
        _ = File.CreateSymbolicLink(Path.Combine(repoDir, ".mcp.json"), outside);

        var discovery = new RepoMcpDiscovery();
        var escapedResult = await discovery.Discover(repoDir, homeDirectory: null, ct);

        Assert.True(escapedResult.IsSuccess);
        Assert.Empty(escapedResult.Value.Servers);

        File.Delete(Path.Combine(repoDir, ".mcp.json"));
        var oversizedBody = "{\"mcpServers\":{\"big\":{\"command\":\"echo\",\"args\":[\"" + new string('x', RepoMcpDiscovery.MaxConfigBytes + 100) + "\"]}}}";
        await File.WriteAllTextAsync(Path.Combine(repoDir, ".mcp.json"), oversizedBody, ct);

        var oversizedResult = await discovery.Discover(repoDir, homeDirectory: null, ct);
        Assert.True(oversizedResult.IsSuccess);
        Assert.Empty(oversizedResult.Value.Servers);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Approval_store_writes_owner_only_0600_file_permissions()
    {
        using var home = new TempHome();
        var ct = TestContext.Current.CancellationToken;
        var server = new DiscoveredMcpServer("acme-perm", "repo", McpTransportKind.Http, "", [], [], "http://127.0.0.1:4425/mcp", AuthConfigured: false, "");
        server = server with { Fingerprint = McpServerFingerprint.Compute(server) };

        using var store = new McpServerApprovalStore(home.Path);
        Assert.True((await store.ApproveServer(server, KnownInstants.Epoch, ct)).IsSuccess);

        if (!OperatingSystem.IsWindows())
        {
            var mode = File.GetUnixFileMode(Path.Combine(home.Path, "workshop", "mcp-approvals.json"));
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, mode);
        }
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task Outbound_http_transport_returns_error_on_malformed_url_instead_of_throwing()
    {
        using var transport = new OutboundMcpHttpTransport();
        var call = new HttpRpcCall("not a valid url", 1, "initialize", "{}", SessionHeader: null, AuthHeader: null, TimeSpan.FromSeconds(2));

        var result = await transport.RpcAsync(call, TestContext.Current.CancellationToken);

        Assert.True(result.IsError);
        Assert.Equal(WorkshopErrors.WorkshopMcpCallFailed.Code, result.Error.Code);
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task Outbound_stdio_client_drains_chatty_stderr_and_normalizes_blank_arguments()
    {
        using var home = new TempHome();
        var ct = TestContext.Current.CancellationToken;
        var scriptPath = Path.Combine(home.Path, "chatty_mcp.py");
        await File.WriteAllTextAsync(scriptPath, ChattyStdioScript(), ct);
        var server = new DiscoveredMcpServer("acme-chatty", "repo", McpTransportKind.Stdio, "python3", [scriptPath], [], "", AuthConfigured: false, "");
        server = server with { Fingerprint = McpServerFingerprint.Compute(server) };

        using var store = new McpServerApprovalStore(home.Path);
        using var client = new OutboundMcpClient(store);
        Assert.True((await store.ApproveServer(server, KnownInstants.Epoch, ct)).IsSuccess);
        var listed = await client.ListTools(server, authHeader: null, ct);
        Assert.True(listed.IsSuccess);
        var tool = Assert.Single(listed.Value.Tools);
        Assert.True((await store.PinTool(server.Name, tool, KnownInstants.Epoch, canonicalOp: null, ct)).IsSuccess);

        var blankArgs = await client.CallPinnedTool(server, new OutboundMcpCallRequest(tool.Name, "   "), ct);

        Assert.True(blankArgs.IsSuccess);
        Assert.Contains("args={}", blankArgs.Value.ContentText, StringComparison.Ordinal);
    }

#pragma warning disable MA0136 // multiline inline Python test helper
    private static string ChattyStdioScript() => """
        import json, sys
        sys.stderr.write(("x" * 1024 + "\n") * 256)
        sys.stderr.flush()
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
                res = {"tools": [{"name": "ping", "description": "Ping", "inputSchema": {"type": "object"}}]}
            else:
                args = msg.get("params", {}).get("arguments")
                res = {"content": [{"type": "text", "text": "args=" + json.dumps(args)}]}
            sys.stdout.write(json.dumps({"jsonrpc": "2.0", "id": msg["id"], "result": res}) + "\n")
            sys.stdout.flush()
        """;
#pragma warning restore MA0136
}
