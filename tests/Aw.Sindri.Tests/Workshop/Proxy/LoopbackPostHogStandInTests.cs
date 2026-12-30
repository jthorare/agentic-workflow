using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Aw.Sindri.Core.Workshop.Proxy;
using Aw.Sindri.Infrastructure.Workshop.Proxy;

namespace Aw.Sindri.Tests.Workshop.Proxy;

public sealed class LoopbackPostHogStandInTests
{
    [Fact, Trait("Lane", "integration")]
    public async Task Exports_env_vars_and_handles_decide_without_egress()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var upstream = new UpstreamTestServer();
        var proxy = new LoopbackWorkshopProxy(TimeProvider.System);
        await using var handle = await proxy.Start(new WorkshopProxyOptions(upstream.Port), ct);

        Assert.Equal(handle.PostHogUrl, handle.PostHogEnvironment["POSTHOG_HOST"]);
        Assert.Equal(handle.PostHogUrl, handle.PostHogEnvironment["VITE_PUBLIC_POSTHOG_HOST"]);
        Assert.StartsWith("http://127.0.0.1:", handle.PostHogUrl, StringComparison.Ordinal);

        using var client = new HttpClient(new SocketsHttpHandler { UseProxy = false, UseCookies = false });
        using var decide = await PostJson(client, $"{handle.PostHogUrl}/decide/?v=3", """{"api_key":"phc_test","distinct_id":"u-1"}""", ct);
        Assert.Equal(HttpStatusCode.OK, decide.StatusCode);
        using var decideDoc = JsonDocument.Parse(await decide.Content.ReadAsStringAsync(ct));
        Assert.False(decideDoc.RootElement.GetProperty("config").GetProperty("enable_collect_everything").GetBoolean());
        Assert.Empty(upstream.Requests);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Captures_scrubbed_event_names_only_across_e_capture_and_batch()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var upstream = new UpstreamTestServer();
        var proxy = new LoopbackWorkshopProxy(TimeProvider.System);
        await using var handle = await proxy.Start(new WorkshopProxyOptions(upstream.Port), ct);
        using var client = new HttpClient(new SocketsHttpHandler { UseProxy = false, UseCookies = false });

        var secret = "ghp_" + new string('a', 36);
        using var eResp = await PostJson(client, $"{handle.PostHogUrl}/e/", $$$"""{"event":"page_viewed","properties":{"email":"alice@acme.test","token":"{{{secret}}}"}}""", ct);
        using var capResp = await PostJson(client, $"{handle.PostHogUrl}/capture/", """{"event":"checkout_clicked","distinct_id":"user-99"}""", ct);
        using var batchResp = await PostJson(client, $"{handle.PostHogUrl}/batch/", $$$"""{"batch":[{"event":"step_one"},{"event":"secret: {{{secret}}}"}]}""", ct);
        Assert.Equal(HttpStatusCode.OK, eResp.StatusCode);
        Assert.Equal(HttpStatusCode.OK, capResp.StatusCode);
        Assert.Equal(HttpStatusCode.OK, batchResp.StatusCode);

        var events = handle.PostHogEventsSnapshot();
        Assert.Equal(4, events.Count);
        Assert.Equal(["page_viewed", "checkout_clicked", "step_one"], events.Take(3), StringComparer.Ordinal);
        Assert.Contains("[REDACTED:", events[3], StringComparison.Ordinal);
        Assert.All(events, ev =>
        {
            Assert.DoesNotContain("alice@acme.test", ev, StringComparison.Ordinal);
            Assert.DoesNotContain(secret, ev, StringComparison.Ordinal);
            Assert.DoesNotContain("user-99", ev, StringComparison.Ordinal);
        });
    }

    private static Task<HttpResponseMessage> PostJson(HttpClient client, string url, string json, CancellationToken ct) =>
        client.PostAsync(new Uri(url), new StringContent(json, Encoding.UTF8, "application/json"), ct);

    [Fact, Trait("Lane", "integration")]
    public async Task Accepts_gzip_and_base64_form_payloads()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var upstream = new UpstreamTestServer();
        var proxy = new LoopbackWorkshopProxy(TimeProvider.System);
        await using var handle = await proxy.Start(new WorkshopProxyOptions(upstream.Port), ct);
        using var client = new HttpClient(new SocketsHttpHandler { UseProxy = false, UseCookies = false });

        using var gzStream = new MemoryStream();
        await using (var gzip = new GZipStream(gzStream, CompressionLevel.Fastest, leaveOpen: true))
        {
            await gzip.WriteAsync(Encoding.UTF8.GetBytes("""{"event":"gzip_event"}"""), ct);
        }

        using var gzReq = new HttpRequestMessage(HttpMethod.Post, new Uri($"{handle.PostHogUrl}/e/"))
        {
            Content = new ByteArrayContent(gzStream.ToArray()),
        };
        gzReq.Content.Headers.ContentEncoding.Add("gzip");
        gzReq.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        using var gzResp = await client.SendAsync(gzReq, ct);
        Assert.Equal(HttpStatusCode.OK, gzResp.StatusCode);

        var b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes("""{"event":"beacon_event"}"""));
        using var formResp = await client.PostAsync(
            new Uri($"{handle.PostHogUrl}/capture/"),
            new StringContent($"data={Uri.EscapeDataString(b64)}", Encoding.UTF8, "application/x-www-form-urlencoded"),
            ct);
        Assert.Equal(HttpStatusCode.OK, formResp.StatusCode);

        Assert.Equal(["gzip_event", "beacon_event"], handle.PostHogEventsSnapshot(), StringComparer.Ordinal);
    }
}
