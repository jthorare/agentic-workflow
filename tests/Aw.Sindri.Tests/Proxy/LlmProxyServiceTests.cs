using System.Net;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Host.Proxy;
using Aw.Sindri.Infrastructure.Telemetry;
using Aw.Sindri.Tests.Sandbox.Egress;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aw.Sindri.Tests.Proxy;

public sealed class LlmProxyServiceTests
{
    private const string ValidLaunchId = "LCH-00000000000000000000000000000001";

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
        ctx.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes("{\"model\":\"claude-sonnet-4-6\"}"));
        ctx.Response.Body = new MemoryStream();

        await service.HandleAsync(ctx, ValidLaunchId, "tok", "anthropic", "v1/messages");

        Assert.Equal(StatusCodes.Status200OK, ctx.Response.StatusCode);
        Assert.NotNull(captured);
        Assert.False(captured.Headers.Contains("Authorization"));
        Assert.False(captured.Headers.Contains("X-Sindri-Launch"));
        Assert.Equal("real-secret", captured.Headers.GetValues("x-api-key").Single());
    }

    private static LlmProxyService CreateService(TelemetryDatabase db, ILaunchFiles launchFiles, HttpMessageHandler handler) =>
        new(
            launchFiles,
            db,
            db,
            new HttpMessageInvoker(handler),
            static (_, _, _) => Task.FromResult<string?>("real-secret"),
            NullLogger<LlmProxyService>.Instance);

    private sealed class StubLaunchFiles(bool valid) : ILaunchFiles
    {
        public Result<Unit> Verify(LaunchId launch, LaunchSecret secret) =>
            valid ? Unit.Value : SindriErrors.AuthLaunchSecret.With("invalid");

        public DateTimeOffset? TurnEndedAt(LaunchId launch) => null;
        public DateTimeOffset? TurnFailedAt(LaunchId launch) => null;
        public bool ToolRunning(LaunchId launch) => false;
        public DateTimeOffset? NudgedAt(LaunchId launch) => null;
        public void MarkNudged(LaunchId launch, DateTimeOffset at) { }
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
