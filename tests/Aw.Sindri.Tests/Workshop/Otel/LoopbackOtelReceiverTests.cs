using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using Aw.Sindri.Core.Workshop.Otel;
using Aw.Sindri.Infrastructure.Workshop.Otel;

namespace Aw.Sindri.Tests.Workshop.Otel;

public sealed class LoopbackOtelReceiverTests
{
    private const string SentinelEmail = "sentinel-pii-94821@acme.test";
    private const string SentinelUuid = "550e8400-e29b-41d4-a716-446655440000";
    private const string SampleTraceId = "4bf92f3577b34da6a3ce929d0e0e4736";
    private const string RootSpanId = "00f067aa0ba902b7";
    private const string DbSpanId = "b9c7c989f97918e1";

    private const string LegacyPayloadJson =
        "{\"resourceSpans\":[{\"resource\":{\"attributes\":[{\"key\":\"service.name\",\"value\":{\"stringValue\":\"spa-demo\"}}]},"
        + "\"scopeSpans\":[{\"spans\":[{\"traceId\":\"1234567890abcdef1234567890abcdef\",\"spanId\":\"abcdef1234567890\","
        + "\"name\":\"GET /items\",\"startTimeUnixNano\":1700000000000000000,\"endTimeUnixNano\":1700000000010000000,"
        + "\"attributes\":[{\"key\":\"code.filepath\",\"value\":{\"stringValue\":\"app/items.py\"}},"
        + "{\"key\":\"code.lineno\",\"value\":{\"intValue\":19}},{\"key\":\"code.function\",\"value\":{\"stringValue\":\"list_items\"}},"
        + "{\"key\":\"db.query.text\",\"value\":{\"stringValue\":\"SELECT * FROM items WHERE owner = 'secret-user' AND limit_val = 50\"}},"
        + "{\"key\":\"http.request.method\",\"value\":{\"stringValue\":\"GET\"}},"
        + "{\"key\":\"url.path\",\"value\":{\"stringValue\":\"/items?token=secret\"}}]}]}]}]}";

    [Fact, Trait("Lane", "integration")]
    public async Task Receiver_rejects_missing_or_invalid_auth_and_non_loopback_host()
    {
        var receiver = new LoopbackOtelReceiver();
        var started = await receiver.Start(TestContext.Current.CancellationToken);
        Assert.True(started.IsSuccess, started.IsError ? started.Error.Message : string.Empty);

        await using var handle = started.Value;
        using var client = new HttpClient();
        var tracesUri = new Uri($"{handle.Endpoint}/v1/traces");
        var portText = handle.Port.ToString(CultureInfo.InvariantCulture);

        using var noAuth = await PostJson(client, tracesUri, authorization: null, """{"resourceSpans":[]}""");
        Assert.Equal(HttpStatusCode.Unauthorized, noAuth.StatusCode);

        using var badScheme = await PostJson(client, tracesUri, "Basic dXNlcjpwYXNz", """{"resourceSpans":[]}""");
        Assert.Equal(HttpStatusCode.Unauthorized, badScheme.StatusCode);

        using var wrongToken = await PostJson(client, tracesUri, "Bearer wrong-token", """{"resourceSpans":[]}""");
        Assert.Equal(HttpStatusCode.Unauthorized, wrongToken.StatusCode);

        var evilHostStatus = await SendRawHttp(handle.Port, $"POST /v1/traces HTTP/1.1\r\nHost: evil.example:{portText}\r\nAuthorization: Bearer {handle.Token}\r\nContent-Length: 20\r\nConnection: close\r\n\r\n{{\"resourceSpans\":[]}}");
        Assert.Equal(403, evilHostStatus);

        var foreignOriginStatus = await SendRawHttp(handle.Port, $"POST /v1/traces HTTP/1.1\r\nHost: 127.0.0.1:{portText}\r\nOrigin: https://evil.example\r\nAuthorization: Bearer {handle.Token}\r\nContent-Length: 20\r\nConnection: close\r\n\r\n{{\"resourceSpans\":[]}}");
        Assert.Equal(403, foreignOriginStatus);

        Assert.Empty(handle.Correlator.SnapshotSpans());
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Receiver_ingests_otlp_json_scrubs_sql_pre_ring_and_correlates_traceparent()
    {
        var receiver = new LoopbackOtelReceiver();
        var started = await receiver.Start(TestContext.Current.CancellationToken);
        Assert.True(started.IsSuccess, started.IsError ? started.Error.Message : string.Empty);

        await using var handle = started.Value;
        using var client = new HttpClient();
        var tracesUri = new Uri($"{handle.Endpoint}/v1/traces");

        using var response = await PostJson(client, tracesUri, $"Bearer {handle.Token}", BuildSampleOtlpPayload());
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var spans = handle.Correlator.SnapshotSpans();
        Assert.Equal(2, spans.Count);
        AssertNoSentinelSql(spans);

        var correlated = handle.Correlator.CorrelateTraceParent($"00-{SampleTraceId}-{RootSpanId}-01");
        Assert.NotNull(correlated);
        Assert.Equal("api-demo", correlated.ServiceName);
        Assert.Equal("POST", correlated.HttpMethod);
        Assert.Equal("/api/orders/:id", correlated.HttpRoute);
        Assert.Equal("src/orders/createOrder.ts:73:createOrder", correlated.HandlerLocation);
        Assert.Equal(["SELECT * FROM orders WHERE email = ? AND account_id = ? AND total > ?"], correlated.SqlQueries);
        Assert.Equal(42.0, correlated.TotalDurationMs, precision: 3);

        var root = Assert.Single(correlated.BuildSpanTree());
        Assert.Equal(OtelSpanId.From(RootSpanId), root.Span.SpanId);
        var child = Assert.Single(root.Children);
        Assert.Equal(OtelSpanId.From(DbSpanId), child.Span.SpanId);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Receiver_supports_gzip_legacy_code_attributes_and_clean_shutdown()
    {
        var receiver = new LoopbackOtelReceiver();
        var started = await receiver.Start(TestContext.Current.CancellationToken);
        Assert.True(started.IsSuccess, started.IsError ? started.Error.Message : string.Empty);

        var handle = started.Value;
        var port = handle.Port;
        await using (handle)
        {
            using var client = new HttpClient();
            using var gzipRequest = new HttpRequestMessage(HttpMethod.Post, new Uri($"{handle.Endpoint}/v1/traces"));
            gzipRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", handle.Token);
            gzipRequest.Content = GzipContent(LegacyPayloadJson);

            using var response = await client.SendAsync(gzipRequest, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            var trace = handle.Correlator.CorrelateRoute("GET", "/items");
            Assert.NotNull(trace);
            Assert.Equal("app/items.py:19:list_items", trace.HandlerLocation);
            Assert.Equal("/items", trace.HttpRoute);
            Assert.Equal(["SELECT * FROM items WHERE owner = ? AND limit_val = ?"], trace.SqlQueries);
        }

        _ = await Assert.ThrowsAnyAsync<SocketException>(async () =>
        {
            using var probe = new TcpClient();
            await probe.ConnectAsync(IPAddress.Loopback, port, TestContext.Current.CancellationToken);
        });
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Receiver_handles_404_405_400_and_chunked_otlp_requests()
    {
        var receiver = new LoopbackOtelReceiver();
        var started = await receiver.Start(TestContext.Current.CancellationToken);
        Assert.True(started.IsSuccess, started.IsError ? started.Error.Message : string.Empty);

        await using var handle = started.Value;
        var portText = handle.Port.ToString(CultureInfo.InvariantCulture);

        var wrongPath = await SendRawHttp(handle.Port, $"POST /v1/logs HTTP/1.1\r\nHost: 127.0.0.1:{portText}\r\nAuthorization: Bearer {handle.Token}\r\nContent-Length: 2\r\nConnection: close\r\n\r\n{{}}");
        Assert.Equal(404, wrongPath);

        var wrongMethod = await SendRawHttp(handle.Port, $"GET /v1/traces HTTP/1.1\r\nHost: 127.0.0.1:{portText}\r\nAuthorization: Bearer {handle.Token}\r\nConnection: close\r\n\r\n");
        Assert.Equal(405, wrongMethod);

        var badJson = await SendRawHttp(handle.Port, $"POST /v1/traces HTTP/1.1\r\nHost: 127.0.0.1:{portText}\r\nAuthorization: Bearer {handle.Token}\r\nContent-Length: 8\r\nConnection: close\r\n\r\nnot-json");
        Assert.Equal(400, badJson);

        var chunk = "{\"resourceSpans\":[]}";
        var chunkHex = chunk.Length.ToString("x", CultureInfo.InvariantCulture);
        var chunked = await SendRawHttp(handle.Port, $"POST /v1/traces HTTP/1.1\r\nHost: 127.0.0.1:{portText}\r\nAuthorization: Bearer {handle.Token}\r\nTransfer-Encoding: chunked\r\nConnection: close\r\n\r\n{chunkHex}\r\n{chunk}\r\n0\r\n\r\n");
        Assert.Equal(200, chunked);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Receiver_survives_null_array_elements_and_keeps_ingesting_traces()
    {
        var receiver = new LoopbackOtelReceiver();
        var started = await receiver.Start(TestContext.Current.CancellationToken);
        Assert.True(started.IsSuccess, started.IsError ? started.Error.Message : string.Empty);

        await using var handle = started.Value;
        using var client = new HttpClient();
        var tracesUri = new Uri($"{handle.Endpoint}/v1/traces");

        using var nullResource = await PostJson(client, tracesUri, $"Bearer {handle.Token}", "{\"resourceSpans\":[null]}");
        Assert.Equal(HttpStatusCode.OK, nullResource.StatusCode);

        using var nestedNulls = await PostJson(client, tracesUri, $"Bearer {handle.Token}", "{\"resourceSpans\":[{\"resource\":{\"attributes\":[null]},\"scopeSpans\":[null,{\"spans\":[null]}]}]}");
        Assert.Equal(HttpStatusCode.OK, nestedNulls.StatusCode);

        using var valid = await PostJson(client, tracesUri, $"Bearer {handle.Token}", BuildSampleOtlpPayload());
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        Assert.NotNull(handle.Correlator.CorrelateTraceParent($"00-{SampleTraceId}-{RootSpanId}-01"));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Receiver_rejects_duplicate_security_headers_smuggled_framing_and_bad_origins()
    {
        var receiver = new LoopbackOtelReceiver();
        var started = await receiver.Start(TestContext.Current.CancellationToken);
        Assert.True(started.IsSuccess, started.IsError ? started.Error.Message : string.Empty);

        await using var handle = started.Value;
        var portText = handle.Port.ToString(CultureInfo.InvariantCulture);

        var dupOrigin = await SendRawHttp(handle.Port, $"POST /v1/traces HTTP/1.1\r\nHost: 127.0.0.1:{portText}\r\nOrigin: https://evil.example\r\nOrigin: http://127.0.0.1:{portText}\r\nAuthorization: Bearer {handle.Token}\r\nContent-Length: 20\r\nConnection: close\r\n\r\n{{\"resourceSpans\":[]}}");
        Assert.Equal(400, dupOrigin);

        var dupAuth = await SendRawHttp(handle.Port, $"POST /v1/traces HTTP/1.1\r\nHost: 127.0.0.1:{portText}\r\nAuthorization: Bearer wrong\r\nAuthorization: Bearer {handle.Token}\r\nContent-Length: 20\r\nConnection: close\r\n\r\n{{\"resourceSpans\":[]}}");
        Assert.Equal(400, dupAuth);

        var teAndCl = await SendRawHttp(handle.Port, $"POST /v1/traces HTTP/1.1\r\nHost: 127.0.0.1:{portText}\r\nAuthorization: Bearer {handle.Token}\r\nTransfer-Encoding: chunked\r\nContent-Length: 20\r\nConnection: close\r\n\r\n0\r\n\r\n");
        Assert.Equal(400, teAndCl);

        var userInfoOrigin = await SendRawHttp(handle.Port, $"POST /v1/traces HTTP/1.1\r\nHost: 127.0.0.1:{portText}\r\nOrigin: http://caller@127.0.0.1:{portText}\r\nAuthorization: Bearer {handle.Token}\r\nContent-Length: 20\r\nConnection: close\r\n\r\n{{\"resourceSpans\":[]}}");
        Assert.Equal(403, userInfoOrigin);

        var queryOrigin = await SendRawHttp(handle.Port, $"POST /v1/traces HTTP/1.1\r\nHost: 127.0.0.1:{portText}\r\nOrigin: http://127.0.0.1:{portText}?x=1\r\nAuthorization: Bearer {handle.Token}\r\nContent-Length: 20\r\nConnection: close\r\n\r\n{{\"resourceSpans\":[]}}");
        Assert.Equal(403, queryOrigin);

        var ipv6Origin = await SendRawHttp(handle.Port, $"POST /v1/traces HTTP/1.1\r\nHost: 127.0.0.1:{portText}\r\nOrigin: http://[::1]:3000\r\nAuthorization: Bearer {handle.Token}\r\nContent-Length: 20\r\nConnection: close\r\n\r\n{{\"resourceSpans\":[]}}");
        Assert.Equal(200, ipv6Origin);
    }

    private static void AssertNoSentinelSql(IReadOnlyList<WorkshopSpan> spans) => Assert.All(spans, static s =>
    {
        Assert.DoesNotContain(SentinelEmail, s.NormalizedSql ?? string.Empty, StringComparison.Ordinal);
        Assert.DoesNotContain(SentinelUuid, s.NormalizedSql ?? string.Empty, StringComparison.Ordinal);
        Assert.DoesNotContain("987654", s.NormalizedSql ?? string.Empty, StringComparison.Ordinal);
    });

    private static string BuildSampleOtlpPayload() =>
        "{\"resourceSpans\":[{\"resource\":{\"attributes\":[{\"key\":\"service.name\",\"value\":{\"stringValue\":\"api-demo\"}}]},"
        + "\"scopeSpans\":[{\"spans\":["
        + "{\"traceId\":\"" + SampleTraceId + "\",\"spanId\":\"" + RootSpanId + "\",\"parentSpanId\":\"\",\"name\":\"POST /api/orders/:id\","
        + "\"startTimeUnixNano\":\"1700000000000000000\",\"endTimeUnixNano\":\"1700000000042000000\",\"attributes\":["
        + "{\"key\":\"code.file.path\",\"value\":{\"stringValue\":\"src/orders/createOrder.ts\"}},"
        + "{\"key\":\"code.line.number\",\"value\":{\"intValue\":\"73\"}},"
        + "{\"key\":\"code.function.name\",\"value\":{\"stringValue\":\"createOrder\"}},"
        + "{\"key\":\"http.request.method\",\"value\":{\"stringValue\":\"POST\"}},"
        + "{\"key\":\"http.route\",\"value\":{\"stringValue\":\"/api/orders/:id\"}}]},"
        + "{\"traceId\":\"" + SampleTraceId + "\",\"spanId\":\"" + DbSpanId + "\",\"parentSpanId\":\"" + RootSpanId + "\",\"name\":\"db.select\","
        + "\"startTimeUnixNano\":\"1700000000010000000\",\"endTimeUnixNano\":\"1700000000028000000\",\"attributes\":["
        + "{\"key\":\"db.statement\",\"value\":{\"stringValue\":\"SELECT * FROM orders WHERE email = '" + SentinelEmail + "' AND account_id = " + SentinelUuid + " AND total > 987654\"}}]}"
        + "]}]}]}";

    private static async Task<HttpResponseMessage> PostJson(HttpClient client, Uri uri, string? authorization, string body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, uri);
        if (authorization is not null)
        {
            _ = request.Headers.TryAddWithoutValidation("Authorization", authorization);
        }

        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static ByteArrayContent GzipContent(string json)
    {
        using var buffer = new MemoryStream();
        using (var gzip = new GZipStream(buffer, CompressionLevel.Fastest, leaveOpen: true))
        {
            gzip.Write(Encoding.UTF8.GetBytes(json));
        }

        var content = new ByteArrayContent(buffer.ToArray());
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        content.Headers.ContentEncoding.Add("gzip");
        return content;
    }

    private static async Task<int> SendRawHttp(int port, string rawRequest)
    {
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, port, TestContext.Current.CancellationToken);
        await using var stream = tcp.GetStream();
        await stream.WriteAsync(Encoding.ASCII.GetBytes(rawRequest), TestContext.Current.CancellationToken);
        using var reader = new StreamReader(stream, Encoding.ASCII);
        var statusLine = await reader.ReadLineAsync(TestContext.Current.CancellationToken);
        Assert.NotNull(statusLine);
        var parts = statusLine.Split(' ');
        return int.Parse(parts[1], CultureInfo.InvariantCulture);
    }
}
