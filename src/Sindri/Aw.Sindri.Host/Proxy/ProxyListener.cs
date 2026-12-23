using System.Net;
using Aw.Kernel;

namespace Aw.Sindri.Host.Proxy;

/// <summary>Opt-in listener for sandboxed launches. No host request logging because the path contains the launch proof.</summary>
internal sealed class ProxyListener(LlmProxyService proxy, Func<DateTimeOffset, CancellationToken, Task<Result<Unit>>> initialize,
    Action<int> publishPort, Func<WebApplicationBuilder> createBuilder) : IHostedService, IAsyncDisposable
{
    private WebApplication? _app;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var ready = await initialize(DateTimeOffset.UtcNow, cancellationToken).ConfigureAwait(false);
        var builder = createBuilder();
        _ = builder.Logging.ClearProviders();
        _ = builder.WebHost.ConfigureKestrel(static server => server.Listen(IPAddress.Loopback, 0));
        _app = builder.Build();
        _app.Run(context => Dispatch(context, proxy, ready.IsSuccess));
        await _app.StartAsync(cancellationToken).ConfigureAwait(false);
        var port = new Uri(_app.Urls.Single()).Port;
        publishPort(port);
    }

    internal static Task Dispatch(HttpContext context, LlmProxyService service, bool ready)
    {
        if (!HttpMethods.IsPost(context.Request.Method) ||
            context.Request.Path.Value?.Split('/') is not ["", "sindri", "proxy", var launch, { Length: > 0 } proof, var provider, "v1", var endpoint])
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }

        if (!ready)
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return context.Response.WriteAsync("SND-QUOTA-002", context.RequestAborted);
        }

        return service.HandleAsync(context, launch, proof, provider, "v1/" + endpoint);
    }

    public Task StopAsync(CancellationToken cancellationToken) => _app?.StopAsync(cancellationToken) ?? Task.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        if (_app is not null)
        {
            await _app.DisposeAsync().ConfigureAwait(false);
            _app = null;
        }
    }
}
