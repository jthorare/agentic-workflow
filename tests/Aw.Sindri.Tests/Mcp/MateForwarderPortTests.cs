using Aw.Sindri.Contracts.Routes;
using System.Net;
using System.Text;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Host;
using Aw.Sindri.Infrastructure.Launch;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.Mcp;

/// <summary>
/// The Mate forwarder (Boards PR 8): the Mate's only way to Sindri. It listens on its own loopback port, answers only POST /sindri/mate/mcp, never trusts a caller's X-Sindri-* headers
/// and adds the Mate launch id and secret itself. A forwarder whose secret is stale gets the control plane's 403, so a wrong secret never reaches MCP.
/// </summary>
public sealed class MateForwarderPortTests(PlainMcpHost plain) : IClassFixture<PlainMcpHost>
{
    private const string Initialize = """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-03-26","capabilities":{},"clientInfo":{"name":"t","version":"1"}}}""";

    private static readonly HttpClient _http = new(new SocketsHttpHandler { UseProxy = false });

    private IServiceProvider Services() => plain.Host.App.Services;

    private async Task<int> Start()
    {
        var port = await Services().GetRequiredService<IMateForwarder>().EnsureStarted(TestContext.Current.CancellationToken);
        Assert.False(port.IsError);
        return port.Value;
    }

    private static Uri Url(int port, string path) => new(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}{path}"));

    private static HttpRequestMessage Post(int port, string path, string body, params (string Name, string Value)[] headers)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Url(port, path)) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        _ = request.Headers.TryAddWithoutValidation("Accept", "application/json, text/event-stream");
        foreach (var (name, value) in headers)
        {
            _ = request.Headers.TryAddWithoutValidation(name, value);
        }

        return request;
    }

    [Fact, Trait("Lane", "integration")]
    public async Task With_a_current_launch_the_forwarder_reaches_the_mate_route_without_any_caller_headers()
    {
        _ = Services().GetRequiredService<IMateLaunch>().Mint();
        var port = await Start();

        using var answer = await _http.SendAsync(Post(port, MateSession.McpPath, Initialize), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_stale_secret_is_refused_by_the_control_plane_with_403_SND_AUTH_003()
    {
        var mate = Services().GetRequiredService<IMateLaunch>().Mint().Value;
        var port = await Start();
        LaunchSecrets.Write(Services().GetRequiredService<LauncherOptions>().SecretsDirectory, mate.Launch, "a-different-secret");

        using var answer = await _http.SendAsync(Post(port, MateSession.McpPath, Initialize), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, answer.StatusCode);
        Assert.Contains("SND-AUTH-003", await answer.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Forged_launch_headers_from_the_caller_are_ignored()
    {
        _ = Services().GetRequiredService<IMateLaunch>().Mint();
        var port = await Start();

        using var answer = await _http.SendAsync(Post(port, MateSession.McpPath, Initialize, (SindriHeaders.Launch, "LCH-00000000000000000000000000000bad"), (SindriHeaders.LaunchSecret, "forged")), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Any_other_path_is_404_and_any_other_method_is_405()
    {
        _ = Services().GetRequiredService<IMateLaunch>().Mint();
        var port = await Start();
        var ct = TestContext.Current.CancellationToken;

        using var other = await _http.SendAsync(Post(port, "/sindri/mcp", Initialize), ct);
        using var status = await _http.SendAsync(Post(port, "/sindri/status", "{}"), ct);
        using var get = await _http.GetAsync(Url(port, MateSession.McpPath), ct);

        Assert.Equal([HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed], [other.StatusCode, status.StatusCode, get.StatusCode]);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_browser_origin_is_403_and_no_mate_launch_is_503()
    {
        var launch = Services().GetRequiredService<IMateLaunch>();
        _ = launch.Mint();
        var port = await Start();
        var ct = TestContext.Current.CancellationToken;

        using var origin = await _http.SendAsync(Post(port, MateSession.McpPath, Initialize, ("Origin", "http://evil.example")), ct);
        launch.Forget();
        using var none = await _http.SendAsync(Post(port, MateSession.McpPath, Initialize), ct);

        Assert.Equal([HttpStatusCode.Forbidden, HttpStatusCode.ServiceUnavailable], [origin.StatusCode, none.StatusCode]);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_body_over_1_MiB_is_refused_with_413_and_never_answered_by_the_control_plane()
    {
        _ = Services().GetRequiredService<IMateLaunch>().Mint();
        var port = await Start();
        var padding = new string('a', (1024 * 1024) + 1);

        using var answer = await _http.SendAsync(Post(port, MateSession.McpPath, "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"x\",\"params\":\"" + padding + "\"}"), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, answer.StatusCode);
        Assert.Contains("SND-MATE-003", await answer.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public void The_request_to_the_control_plane_drops_authorization_cookies_and_every_caller_X_Sindri_header_before_the_real_secret_is_added()
    {
        var context = new DefaultHttpContext();
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes("{}"));
        context.Request.Headers.Authorization = "Bearer a-human-token";
        context.Request.Headers.Cookie = "session=stolen";
        context.Request.Headers[SindriHeaders.Token] = "human-token";
        context.Request.Headers[SindriHeaders.Caller] = "human";
        context.Request.Headers[SindriHeaders.Repo] = "alpha";
        context.Request.Headers[SindriHeaders.Launch] = "LCH-00000000000000000000000000000bad";
        context.Request.Headers[SindriHeaders.LaunchSecret] = "forged";
        context.Request.Headers.Accept = "application/json";
        context.Request.ContentType = "application/json";
        var real = Services().GetRequiredService<IMateLaunch>().Mint().Value;

        using var forwarded = MateForwarderService.Build(context.Request, control: 7410, real);

        var names = forwarded.Headers.Select(static h => h.Key).Concat(forwarded.Content!.Headers.Select(static h => h.Key)).ToList();
        Assert.DoesNotContain("Authorization", names, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("Cookie", names, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(["X-Sindri-Launch", "X-Sindri-Launch-Secret"], names.Where(static n => n.StartsWith("X-Sindri-", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.Equal(real.Launch.Value, Assert.Single(forwarded.Headers.GetValues(SindriHeaders.Launch)), StringComparer.Ordinal);
        Assert.Equal(real.Secret.Value, Assert.Single(forwarded.Headers.GetValues(SindriHeaders.LaunchSecret)), StringComparer.Ordinal);
        Assert.Contains("Accept", names, StringComparer.OrdinalIgnoreCase);
    }
}
