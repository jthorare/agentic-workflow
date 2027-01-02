using Aw.Sindri.Cli.Mcp;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Mcp;
using Aw.Sindri.Core.Toolkits;
using Aw.Sindri.Host.Mcp;
using Aw.Sindri.Infrastructure.Toolkits;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.Toolkits;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.Mcp;

[Lane(TestLane.Integration)]
public sealed class McpGatewayRestartTests
{
    private const string Initialize = """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-03-26","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""";
    private const string Call = """{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"workflow_blocks","arguments":{}}}""";
    private const string Changed = "notifications/tools/list_changed";

    [Fact(Timeout = 60_000)]
    public async Task One_stdio_session_receives_toolkit_changes_and_calls_the_restarted_host_on_its_new_port()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var first = await GoldenHost.Start(temporary: true, ct, extra: static services => services.AddSingleton<IToolkitProcessLauncher, ToolkitSupervisorTests.FakeLauncher>());
        await using var second = await GoldenHost.Start(temporary: true, ct);
        Assert.NotEqual(first.Http.BaseAddress, second.Http.BaseAddress);
        var address = first.Http.BaseAddress;
        var retry = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var handler = new SocketsHttpHandler { UseProxy = false };
        using var bridge = new McpGatewayBridge(_ => Locate(Volatile.Read(ref address), retry), handler, McpGatewayOptions.Default, new Dictionary<string, string>(StringComparer.Ordinal), TextWriter.Null);
        await using var session = new McpGatewayBridgeTests.GatewaySession(bridge, ct);
        var output = session.Output;
        session.Input.Send(Initialize);
        await WaitFor(() => first.App.Services.GetRequiredService<McpCatalogChanges>().HasListeners, ct);
        await StartAndStop(first, ct);
        await WaitFor(() => Notifications(output) >= 2, ct);
        await first.DisposeAsync();
        Volatile.Write(ref address, null);
        session.Input.Send(Call);
        await retry.Task.WaitAsync(ct);
        Volatile.Write(ref address, second.Http.BaseAddress);
        await WaitFor(() => output.ToString().AsSpan().Count('\n') >= 5, ct);
        var frames = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(static line => JsonNode.Parse(line)!).ToList();
        Assert.All(frames, static frame => Assert.Equal("2.0", (string?)frame["jsonrpc"]));
        Assert.NotNull(Assert.Single(frames, static frame => (int?)frame["id"] == 2)["result"]);
        Assert.Equal(3, Notifications(output));
        session.Input.Complete();
        Assert.Equal(0, await session.Run);
    }

    private static ValueTask<Uri?> Locate(Uri? address, TaskCompletionSource retry)
    {
        if (address is null)
        {
            _ = retry.TrySetResult();
        }

        return ValueTask.FromResult(address);
    }

    private static async Task StartAndStop(GoldenHost first, CancellationToken ct)
    {
        var runtime = first.App.Services.GetRequiredService<IToolkitRuntime>();
        var toolkit = new Toolkit("triage", "/tk/triage", ToolkitState.Built, "h", DateTimeOffset.UnixEpoch, Manifest: null, CreatedBy: "human");
        Assert.True((await runtime.Start(toolkit, ct)).IsSuccess);
        Assert.True((await runtime.Stop(toolkit.Name, ct)).IsSuccess);
    }

    private static int Notifications(McpGatewayBridgeTests.SharedWriter output) => output.ToString().Split(Changed, StringSplitOptions.None).Length - 1;

    private static async Task WaitFor(Func<bool> ready, CancellationToken ct)
    {
        while (!ready())
        {
            await Task.Delay(10, ct);
        }
    }
}
