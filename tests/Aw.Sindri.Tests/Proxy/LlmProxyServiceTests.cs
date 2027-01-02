using System.IO.Pipelines;
using System.Net;
using System.Text;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Billing;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Secrets;
using Aw.Sindri.Features.ExtraUsage;
using Aw.Sindri.Host;
using Aw.Sindri.Host.Proxy;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Launch.Usage;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Sandbox;
using Aw.Sindri.Infrastructure.Secrets;
using Aw.Sindri.Infrastructure.Telemetry;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Connections;
using Aw.Sindri.Tests.Sandbox.Egress;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Proxy;

public sealed class LlmProxyServiceTests
{
    private const string ValidLaunchId = "LCH-00000000000000000000000000000001";

    [Fact, Trait("Lane", "unit")]
    public void Json_and_fragmented_events_have_identical_usage()
    {
        var json = """{"type":"response.completed","model":"gpt-5","usage":{"input_tokens":18,"input_tokens_details":{"cached_tokens":8},"output_tokens":2}}""";
        var single = new ProxyUsage(events: false);
        single.Feed(Encoding.UTF8.GetBytes(json));
        var streamed = new ProxyUsage(events: true);
        var bytes = Encoding.UTF8.GetBytes($"event: response.completed\r\ndata: {json}\r\n\r\ndata: [DONE]");
        for (var i = 0; i < bytes.Length; i++)
        {
            streamed.Feed(bytes.AsSpan(i, 1));
        }

        Assert.Equal(new ModelTokens("gpt-5", 10, 8, 0, 2), single.Finish());
        Assert.Equal(single.Finish(), streamed.Finish());
    }

    [Fact]
    [Trait("Lane", "unit")]
    public async Task HandleAsync_RefusesOriginHeader_With403SndApi008()
    {
        using var temp = new TempDirectory();
        var dbPath = Path.Combine(temp.Path, "telemetry.db");
        await using var db = new TelemetryDatabase(dbPath, 10m);
        var service = CreateService(db, new StubLaunchFiles(valid: true), new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));

        var ctx = new DefaultHttpContext();
        ctx.Request.Method = "POST";
        ctx.Request.Path = $"/sindri/proxy/{ValidLaunchId}/tok/anthropic/v1/messages";
        ctx.Request.Headers.Origin = "https://evil.example";
        ctx.Response.Body = new MemoryStream();

        await service.HandleAsync(ctx, ValidLaunchId, "tok", "anthropic", "v1/messages");

        Assert.Equal(StatusCodes.Status403Forbidden, ctx.Response.StatusCode);
        ctx.Response.Body.Position = 0;
        var body = await new StreamReader(ctx.Response.Body).ReadToEndAsync(TestContext.Current.CancellationToken);
        Assert.Contains("SND-API-008", body, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Lane", "unit")]
    public async Task HandleAsync_RefusesInvalidLaunchToken_With403SndAuth003()
    {
        using var temp = new TempDirectory();
        var dbPath = Path.Combine(temp.Path, "telemetry.db");
        await using var db = new TelemetryDatabase(dbPath, 10m);
        var service = CreateService(db, new StubLaunchFiles(valid: false), new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));

        var ctx = new DefaultHttpContext();
        ctx.Request.Method = "POST";
        ctx.Request.Path = $"/sindri/proxy/{ValidLaunchId}/bad/anthropic/v1/messages";
        ctx.Response.Body = new MemoryStream();

        await service.HandleAsync(ctx, ValidLaunchId, "bad", "anthropic", "v1/messages");

        Assert.Equal(StatusCodes.Status403Forbidden, ctx.Response.StatusCode);
        ctx.Response.Body.Position = 0;
        var body = await new StreamReader(ctx.Response.Body).ReadToEndAsync(TestContext.Current.CancellationToken);
        Assert.Contains("SND-AUTH-003", body, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Lane", "unit")]
    public async Task HandleAsync_StripsInboundAuthHeaders_AndInjectsSecret()
    {
        using var temp = new TempDirectory();
        var dbPath = Path.Combine(temp.Path, "telemetry.db");
        await using var db = new TelemetryDatabase(dbPath, 10m);
        var init = await db.InitializeAsync(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero), TestContext.Current.CancellationToken);
        Assert.True(init.IsSuccess);

        HttpRequestMessage? captured = null;
        var handler = new StubHandler(req =>
        {
            captured = req;
            var resp = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"id\":\"msg_1\"}", Encoding.UTF8, "application/json"),
            };
            resp.Headers.Add("request-id", "req_123");
            return resp;
        });

        var service = CreateService(db, new StubLaunchFiles(valid: true), handler);
        var ctx = new DefaultHttpContext();
        ctx.Request.Method = "POST";
        ctx.Request.Path = $"/sindri/proxy/{ValidLaunchId}/tok/anthropic/v1/messages";
        ctx.Request.ContentType = "application/json";
        ctx.Request.Headers.Authorization = "Bearer attacker";
        ctx.Request.Headers["x-api-key"] = "attacker-key";
        ctx.Request.Headers["X-Sindri-Launch"] = "spoof";
        ctx.Request.Body = new MemoryStream("""{"model":"claude-sonnet-4-6","max_tokens":20}"""u8.ToArray());
        ctx.Response.Body = new MemoryStream();

        await service.HandleAsync(ctx, ValidLaunchId, "tok", "anthropic", "v1/messages");

        Assert.Equal(StatusCodes.Status200OK, ctx.Response.StatusCode);
        Assert.NotNull(captured);
        Assert.False(captured.Headers.Contains("Authorization"));
        Assert.False(captured.Headers.Contains("X-Sindri-Launch"));
        Assert.Equal("real-secret", captured.Headers.GetValues("x-api-key").Single());
    }

    [Theory]
    [Trait("Lane", "integration")]
    [InlineData("anthropic", "v1/messages", 78)]
    [InlineData("openai", "v1/responses", 34)]
    public async Task Stream_cost_matches_the_settled_reservation(string provider, string path, long cost)
    {
        using var temp = new TempDirectory();
        var file = Path.Combine(temp.Path, "telemetry.db");
        var cancellation = TestContext.Current.CancellationToken;
        await using var db = new TelemetryDatabase(file, 10m);
        Assert.True((await db.InitializeAsync(DateTimeOffset.UnixEpoch, cancellation)).IsSuccess);
        var anthropic = string.Equals(provider, "anthropic", StringComparison.Ordinal);
        var body = anthropic
            ? "data: {\"message\":{\"model\":\"claude-sonnet-4\",\"usage\":{\"input_tokens\":10,\"cache_read_input_tokens\":10,\"cache_creation_input_tokens\":4}}}\n\ndata: {\"usage\":{\"output_tokens\":1}}\n\ndata: {\"usage\":{\"output_tokens\":2}}\n\ndata: {\"type\":\"message_stop\"}\n\n"
            : "data: {\"type\":\"response.completed\",\"response\":{\"model\":\"gpt-5\",\"usage\":{\"input_tokens\":18,\"input_tokens_details\":{\"cached_tokens\":8},\"output_tokens\":2}}}\n\n";
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "text/event-stream") });
        var service = CreateService(db, new StubLaunchFiles(valid: true), handler);
        var ctx = new DefaultHttpContext();
        ctx.Request.Method = "POST";
        ctx.Request.Body = new MemoryStream(anthropic
            ? """{"model":"claude-sonnet-4","max_tokens":20}"""u8.ToArray()
            : """{"model":"gpt-5","max_output_tokens":20}"""u8.ToArray());
        ctx.Response.Body = new MemoryStream();
        ctx.Request.Path = $"/sindri/proxy/{ValidLaunchId}/tok/{provider}/{path}";
        await ProxyListener.Dispatch(ctx, service, ready: true);
        ctx.Response.Body.Position = 0;
        Assert.Equal(body, await new StreamReader(ctx.Response.Body).ReadToEndAsync(cancellation));

        await using var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={file};Pooling=false");
        await connection.OpenAsync(cancellation);
        await using var query = connection.CreateCommand();
        query.CommandText = "SELECT input_tokens, output_tokens, cache_read_tokens, cache_write_tokens, cost_micro_usd, actual_micro_usd FROM proxy_calls p JOIN quota_reservations q ON q.id=p.reservation_id WHERE q.state=2";
        await using var row = await query.ExecuteReaderAsync(cancellation);
        Assert.True(await row.ReadAsync(cancellation));
        Assert.Equal(10, row.GetInt64(0));
        Assert.Equal(2, row.GetInt64(1));
        Assert.Equal(anthropic ? 10 : 8, row.GetInt64(2));
        Assert.Equal(anthropic ? 4 : 0, row.GetInt64(3));
        Assert.Equal(cost, row.GetInt64(4));
        Assert.Equal(cost, row.GetInt64(5));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Registered_listener_refuses_a_provider_that_the_launch_did_not_receive()
    {
        using var temp = new TempDirectory();
        var services = new ServiceCollection();
        var launches = new LaunchSecretRegistry();
        launches.Put(LaunchId.From(ValidLaunchId), new Dictionary<string, string>(StringComparer.Ordinal) { ["OPENAI_BASE_URL"] = "assigned" });
        var credentials = new FakeConnectionSecrets();
        var pointer = credentials.Store(ConnectionName.Parse("anthropic:work").Value, new TokenSet("fixture", RefreshToken: null, ExpiresAt: null)).Value;
        _ = services.AddLogging().AddSingleton(TimeProvider.System).AddSingleton(new LauncherOptions(temp.Path)).AddSingleton<ILaunchSecrets>(launches)
            .AddSingleton<ILaunchFiles>(new StubLaunchFiles(valid: true)).AddSingleton<IConnectionSecrets>(credentials)
            .AddSingleton<ISecretPointers>(new PointerSecrets(static _ => null, new FakeToolRunner(ToolRun.Missing)));
        _ = Composition.RegisterProxy(services, name => name switch
        {
            "AW_SINDRI_PROXY_ANTHROPIC" => pointer.ToString(),
            "AW_SINDRI_PROXY_DAILY_USD" => "10",
            _ => null,
        });
        await using var host = services.BuildServiceProvider();
        Assert.Contains(host.GetServices<IHostedService>(), service => service is ProxyListener);
        var db = host.GetRequiredService<TelemetryDatabase>();
        Assert.True((await db.InitializeAsync(DateTimeOffset.UnixEpoch, TestContext.Current.CancellationToken)).IsSuccess);
        var ctx = new DefaultHttpContext();
        ctx.Request.Method = "POST";
        ctx.Request.Path = $"/sindri/proxy/{ValidLaunchId}/tok/anthropic/v1/messages";
        ctx.Response.Body = new MemoryStream();
        await ProxyListener.Dispatch(ctx, host.GetRequiredService<LlmProxyService>(), ready: true);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, ctx.Response.StatusCode);
        Assert.True(host.GetRequiredService<ILaunchFiles>().QuotaRefused(LaunchId.From(ValidLaunchId)));
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("invalid", 0, 400)]
    [InlineData("application/json", 10_485_761, 413)]
    [InlineData("application/json", 50_000, 429)]
    [InlineData("application/json", 1, 429, 10_000)]
    public async Task Rejected_upload_leaves_the_entire_budget_available(string contentType, int size, int status, int output = 20)
    {
        using var temp = new TempDirectory();
        var ct = TestContext.Current.CancellationToken;
        await using var db = new TelemetryDatabase(Path.Combine(temp.Path, "telemetry.db"), 0.10m);
        Assert.True((await db.InitializeAsync(DateTimeOffset.UnixEpoch, ct)).IsSuccess);
        var service = CreateService(db, new StubLaunchFiles(valid: true), new StubHandler(_ => throw new InvalidOperationException("Unexpected send")));
        var context = new DefaultHttpContext();
        context.Request.Method = "POST";
        context.Request.ContentType = contentType;
        var text = new string('a', size);
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(string.Create(System.Globalization.CultureInfo.InvariantCulture, $$"""{"model":"claude-sonnet-4","max_tokens":{{output}},"messages":[{"role":"user","content":"{{text}}"}]}""")));
        await service.HandleAsync(context, ValidLaunchId, "tok", "anthropic", "v1/messages");
        Assert.Equal(status, context.Response.StatusCode);
        Assert.True((await db.ReserveAsync("next", 100_000, RealTime.NowOffset, ct)).IsSuccess);
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData(null, "oauth-2025-04-20")]
    [InlineData("oauth-2025-04-20,other", "oauth-2025-04-20,other")]
    [InlineData("other", "other,oauth-2025-04-20")]
    public async Task A_claude_subscription_token_goes_out_as_bearer_with_its_beta_flag(string? sent, string expected)
    {
        using var temp = new TempDirectory();
        await using var db = new TelemetryDatabase(Path.Combine(temp.Path, "telemetry.db"), 10m);
        Assert.True((await db.InitializeAsync(DateTimeOffset.UnixEpoch, TestContext.Current.CancellationToken)).IsSuccess);
        HttpRequestMessage? captured = null;
        var service = CreateService(db, new StubLaunchFiles(valid: true), new StubHandler(request =>
        {
            captured = request;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") };
        }), secret: "sk-ant-oat01-fixture");
        var context = Request();
        if (sent is not null)
        {
            context.Request.Headers["anthropic-beta"] = sent;
        }

        await service.HandleAsync(context, ValidLaunchId, "tok", "anthropic", "v1/messages");

        Assert.NotNull(captured);
        Assert.Equal(("Bearer", "sk-ant-oat01-fixture"), (captured.Headers.Authorization?.Scheme, captured.Headers.Authorization?.Parameter));
        Assert.False(captured.Headers.Contains("x-api-key"));
        Assert.Equal(expected, string.Join(',', captured.Headers.GetValues("anthropic-beta")));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_request_past_the_daily_cap_asks_the_owner_and_an_approval_lets_the_retry_through()
    {
        using var temp = new TempDirectory();
        var ct = TestContext.Current.CancellationToken;
        await using var db = new TelemetryDatabase(Path.Combine(temp.Path, "telemetry.db"), 0.000001m);
        Assert.True((await db.InitializeAsync(DateTimeOffset.UnixEpoch, ct)).IsSuccess);
        var time = new FakeTimeProvider(new DateTimeOffset(2027, 1, 2, 12, 0, 0, TimeSpan.Zero));
        var launches = new StubLaunchFiles(valid: true);
        await using var services = new ServiceCollection().AddScoped<Kernel.Services.IService<RecordCapRefusalRequest, ExtraUsageAsk>>(_ =>
            new RecordCapRefusalService(db, new ExtraUsageLog(new HeldLease(), ledger: null!, events: null!), time)).BuildServiceProvider();   // why: without a lease the log writes nothing
        var alerting = new AlertingQuotaStore(db, services.GetRequiredService<IServiceScopeFactory>(), NullLogger<AlertingQuotaStore>.Instance);
        var service = CreateService(alerting, launches, new StubHandler(static _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") }), time: time);
        var refused = Request();
        await service.HandleAsync(refused, ValidLaunchId, "tok", "anthropic", "v1/messages");
        Assert.Equal(StatusCodes.Status429TooManyRequests, refused.Response.StatusCode);
        var ask = Assert.Single((await db.ListAsync(time.GetUtcNow(), ct)).Value);
        Assert.Equal((ValidLaunchId, ExtraUsageState.Asking), (ask.Launch.Value, ask.State));

        Assert.True((await db.DecideAsync(new(ask.Launch, ExtraUsageAction.Approve), time.GetUtcNow(), ct)).IsSuccess);
        var retried = Request();
        await service.HandleAsync(retried, ValidLaunchId, "tok", "anthropic", "v1/messages");

        Assert.Equal(StatusCodes.Status200OK, retried.Response.StatusCode);
    }

    /// <summary>The final count comes after the text, when the provider has already billed it: cutting there would only lose the ending.</summary>
    [Fact, Trait("Lane", "integration")]
    public async Task A_response_that_costs_more_than_its_reserve_is_forwarded_whole_and_settled_at_its_real_cost()
    {
        using var temp = new TempDirectory();
        var ct = TestContext.Current.CancellationToken;
        var file = Path.Combine(temp.Path, "telemetry.db");
        await using var db = new TelemetryDatabase(file, 10m);
        Assert.True((await db.InitializeAsync(DateTimeOffset.UnixEpoch, ct)).IsSuccess);
        const string Body = "data: {\"type\":\"message_start\",\"message\":{\"model\":\"claude-sonnet-4\",\"usage\":{\"input_tokens\":10,\"output_tokens\":1}}}\n\n" +
            "data: {\"type\":\"message_delta\",\"usage\":{\"output_tokens\":100000}}\n\n" +
            "data: {\"type\":\"message_stop\"}\n\n";
        var service = CreateService(db, new StubLaunchFiles(valid: true), new StubHandler(static _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Body, Encoding.UTF8, "text/event-stream") }));
        var context = Request();

        await service.HandleAsync(context, ValidLaunchId, "tok", "anthropic", "v1/messages");

        Assert.Equal(Body, Encoding.UTF8.GetString(((MemoryStream)context.Response.Body).ToArray()));
        Assert.Equal((1_500_030L, 1_500_030L, null), await Settled(file, ct));
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task A_stream_whose_lease_ran_out_is_cut_at_the_next_heartbeat()
    {
        using var temp = new TempDirectory();
        var ct = TestContext.Current.CancellationToken;
        var file = Path.Combine(temp.Path, "telemetry.db");
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero));
        await using var db = new TelemetryDatabase(file, 10m, leaseTtl: TimeSpan.FromSeconds(30));
        Assert.True((await db.InitializeAsync(time.GetUtcNow(), ct)).IsSuccess);
        var upstream = new Pipe();
        var sent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var service = CreateService(db, new StubLaunchFiles(valid: true), new StubHandler(_ =>
        {
            sent.SetResult();   // the heartbeat timer starts before the request goes out
            return Events(upstream);
        }), time: time);
        var call = service.HandleAsync(Request(), ValidLaunchId, "tok", "anthropic", "v1/messages");
        await sent.Task.WaitAsync(ct);

        time.Advance(TimeSpan.FromMinutes(1));
        await call.WaitAsync(ct);

        var (cost, actual, error) = await Settled(file, ct);
        Assert.Equal("Stream interrupted", error);
        Assert.Equal(cost, actual);
        Assert.True(actual > 0);
    }

    private static DefaultHttpContext Request()
    {
        var context = new DefaultHttpContext();
        context.Request.Method = "POST";
        context.Request.ContentType = "application/json";
        context.Request.Body = new MemoryStream("""{"model":"claude-sonnet-4","max_tokens":20}"""u8.ToArray());
        context.Response.Body = new MemoryStream();
        return context;
    }

    private static HttpResponseMessage Events(Pipe upstream)
    {
        var content = new StreamContent(upstream.Reader.AsStream());
        content.Headers.ContentType = new("text/event-stream");
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    private static async Task<(long Cost, long Actual, string? Error)> Settled(string file, CancellationToken ct)
    {
        await using var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={file};Pooling=false");
        await connection.OpenAsync(ct);
        await using var query = connection.CreateCommand();
        query.CommandText = "SELECT cost_micro_usd, actual_micro_usd, error_summary FROM proxy_calls p JOIN quota_reservations q ON q.id=p.reservation_id WHERE q.state=2";
        await using var row = await query.ExecuteReaderAsync(ct);
        Assert.True(await row.ReadAsync(ct));
        return (row.GetInt64(0), row.GetInt64(1), await row.IsDBNullAsync(2, ct) ? null : row.GetString(2));
    }

    private static LlmProxyService CreateService(IQuotaLedgerStore db, ILaunchFiles launchFiles, HttpMessageHandler handler, string secret = "real-secret", TimeProvider? time = null) =>
        new(
            launchFiles,
            db,
            new HttpMessageInvoker(handler),
            (_, _, _) => Task.FromResult<string?>(secret),
            NullLogger<LlmProxyService>.Instance,
            static events => new ProxyUsage(events),
            time ?? TimeProvider.System);

    private sealed class StubLaunchFiles(bool valid) : ILaunchFiles
    {
        private LaunchId? _refused;

        public void MarkQuotaRefused(LaunchId launch) => _refused = launch;

        public bool QuotaRefused(LaunchId launch) => _refused is { } refused && launch.Equals(refused);

        public Result<Unit> Verify(LaunchId launch, LaunchSecret secret) =>
            valid ? Unit.Value : SindriErrors.AuthLaunchSecret.With("invalid");

        public DateTimeOffset? TurnEndedAt(LaunchId launch) => null;
        public DateTimeOffset? TurnFailedAt(LaunchId launch) => null;
        public bool ToolRunning(LaunchId launch) => false;

        public bool BackgroundRunning(LaunchId launch) => false;
        public DateTimeOffset? NudgedAt(LaunchId launch) => null;
        public void MarkNudged(LaunchId launch, DateTimeOffset at) { }
        public DateTimeOffset? RemindedAt(LaunchId launch) => null;
        public void MarkReminded(LaunchId launch, DateTimeOffset at) { }
        public void Forget(LaunchId launch) { }
        public IReadOnlyList<LaunchId> Launches() => [];
        public IReadOnlyList<LaunchId> SessionHomeLaunches() => [];
        public int SweepStale(DateTimeOffset now, TimeSpan maxAge, Func<LaunchId, bool> isAlive) => 0;
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> fn) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(fn(request));
    }
}
