using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Toolkits;
using Aw.Sindri.Infrastructure.Toolkits;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Toolkits;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Mcp;

[Lane(TestLane.Integration)]
public sealed class McpCatalogStreamTests
{
    private static readonly Uri _stream = new("/sindri/mcp/catalog-stream", UriKind.Relative);

    [Fact(Timeout = 30_000)]
    public async Task Catalog_stream_refuses_browser_origins()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct);
        using var request = new HttpRequestMessage(HttpMethod.Get, _stream);
        request.Headers.Add("Origin", "http://localhost");
        using var response = await host.Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact(Timeout = 30_000)]
    public async Task Catalog_stream_announces_every_toolkit_transition_in_order()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct, extra: static services => services.AddSingleton<IToolkitProcessLauncher, ToolkitSupervisorTests.FakeLauncher>());
        using var response = await host.Http.GetAsync(_stream, HttpCompletionOption.ResponseHeadersRead, ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct));
        var revision = await Read(reader, "boot", ct);

        var runtime = host.App.Services.GetRequiredService<IToolkitRuntime>();
        var toolkit = new Toolkit("triage", "/tk/triage", ToolkitState.Built, "h", DateTimeOffset.UnixEpoch, Manifest: null, CreatedBy: "human");
        _ = await runtime.Start(toolkit, ct);
        _ = await runtime.Start(toolkit, ct);
        _ = await runtime.Pause(toolkit.Name, ct);
        _ = await runtime.Resume(toolkit.Name, ct);
        _ = await runtime.Stop(toolkit.Name, ct);
        foreach (var reason in new[] { "start", "pause", "resume", "stop" })
        {
            Assert.Equal(++revision, await Read(reader, reason, ct));
        }
    }

    [Fact(Timeout = 30_000)]
    public async Task An_edited_surface_and_a_local_Executor_deployment_each_refresh_the_catalog()
    {
        var ct = TestContext.Current.CancellationToken;
        using var data = new TempHome();
        var environment = new Dictionary<string, string>(StringComparer.Ordinal) { ["EXECUTOR_DATA_DIR"] = data.Path };
        await using var host = await GoldenHost.Start(temporary: true, ct, environment: environment);
        _ = Directory.CreateDirectory(Path.Combine(host.Home, "executor"));
        await File.WriteAllTextAsync(Path.Combine(host.Home, "executor", "enabled"), "test", ct);
        using var response = await host.Http.GetAsync(_stream, HttpCompletionOption.ResponseHeadersRead, ct);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct));
        var revision = await Read(reader, "boot", ct);
        var clock = Assert.IsType<FakeTimeProvider>(host.App.Services.GetRequiredService<TimeProvider>());
        await File.WriteAllTextAsync(Path.Combine(host.Home, "profile", "profile.yaml"), GoldenHost.ProfileYaml + "mcp:\n  surface: compact\n", ct);
        clock.Advance(TimeSpan.FromMilliseconds(250));
        Assert.Equal(revision + 1, await Read(reader, "surface", ct));

        _ = Directory.CreateDirectory(Path.Combine(data.Path, "apps-host", "versions", "demo"));
        clock.Advance(TimeSpan.FromMilliseconds(250));
        Assert.Equal(revision + 2, await Read(reader, "executor", ct));
    }

    [Fact(Timeout = 30_000)]
    public async Task A_second_gateway_sees_a_surface_change_when_the_first_monitor_disconnects()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct);
        using var first = await host.Http.GetAsync(_stream, HttpCompletionOption.ResponseHeadersRead, ct);
        using var second = await host.Http.GetAsync(_stream, HttpCompletionOption.ResponseHeadersRead, ct);
        using var reader = new StreamReader(await second.Content.ReadAsStreamAsync(ct));
        var revision = await Read(reader, "boot", ct);
        await File.WriteAllTextAsync(Path.Combine(host.Home, "profile", "profile.yaml"), GoldenHost.ProfileYaml + "mcp:\n  surface: compact\n", ct);
        first.Dispose();
        Assert.Equal(revision + 1, await Read(reader, "surface", ct));
    }

    private static async Task<long> Read(StreamReader reader, string reason, CancellationToken ct)
    {
        var line = await reader.ReadLineAsync(ct);
        Assert.NotNull(line);
        Assert.StartsWith("data: ", line, StringComparison.Ordinal);
        var message = JsonNode.Parse(line[6..])!;
        Assert.Equal(reason, (string?)message["reason"]);
        Assert.Equal(string.Empty, await reader.ReadLineAsync(ct));
        return (long)message["revision"]!;
    }
}
