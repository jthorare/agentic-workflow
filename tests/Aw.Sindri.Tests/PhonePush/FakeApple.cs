using System.Collections.Concurrent;
using System.Net;
using Aw.Sindri.Host.Listeners;
using Aw.Sindri.Infrastructure.PhonePush;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;

namespace Aw.Sindri.Tests.PhonePush;

/// <summary>Apple's push server on loopback, HTTP/2 without TLS. Each request gets the next queued answer, else the answer of its address, else 200.</summary>
internal sealed class FakeApple : IAsyncDisposable
{
    private readonly WebApplication _app;

    private FakeApple(WebApplication app)
    {
        _app = app;
    }

    public ConcurrentQueue<(int Status, string? Body)> Next { get; } = new();

    public ConcurrentDictionary<string, (int Status, string? Body)> ByAddress { get; } = new(StringComparer.Ordinal);

    public ConcurrentQueue<Request> Requests { get; } = new();

    public Uri Address => new(_app.Urls.First());

    public ApplePushHosts Hosts => new(Address, Address);

    public static async Task<FakeApple> Start()
    {
        var builder = WebApplication.CreateSlimBuilder([LoopbackBuilder.NoConfigReload]);
        _ = builder.WebHost.ConfigureKestrel(static k => k.Listen(IPAddress.Loopback, 0, static o => o.Protocols = HttpProtocols.Http2));
        var app = builder.Build();
        var apple = new FakeApple(app);
        app.Run(apple.Answer);
        await app.StartAsync(TestContext.Current.CancellationToken);
        return apple;
    }

    public async ValueTask DisposeAsync() => await _app.DisposeAsync();

    private async Task Answer(HttpContext context)
    {
        using var reader = new StreamReader(context.Request.Body);
        var headers = context.Request.Headers.ToDictionary(static h => h.Key, static h => h.Value.ToString(), StringComparer.OrdinalIgnoreCase);
        var path = context.Request.Path.Value!;
        Requests.Enqueue(new Request(context.Request.Protocol, context.Request.Method, path, headers, await reader.ReadToEndAsync(context.RequestAborted)));
        var (status, body) = Next.TryDequeue(out var queued) ? queued
            : ByAddress.TryGetValue(path[(path.LastIndexOf('/') + 1)..], out var known) ? known : (200, null);
        context.Response.StatusCode = status;
        if (body is not null)
        {
            await context.Response.WriteAsync(body, context.RequestAborted);
        }
    }

    internal sealed record Request(string Protocol, string Method, string Path, IReadOnlyDictionary<string, string> Headers, string Body);
}
