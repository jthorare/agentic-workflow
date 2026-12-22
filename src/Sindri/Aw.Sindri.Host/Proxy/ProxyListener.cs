using System.Globalization;
using System.Net;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Secrets;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Sandbox;
using Aw.Sindri.Infrastructure.Telemetry;

namespace Aw.Sindri.Host.Proxy;

/// <summary>Opt-in listener for sandboxed launches. No host request logging because the path contains the launch proof.</summary>
internal sealed class ProxyListener(LauncherOptions options, LlmProxyService proxy, TelemetryDatabase database,
    IReadOnlyDictionary<string, SecretPointer> pointers) : IHostedService, IAsyncDisposable
{
    private WebApplication? _app;

    internal static void Register(IServiceCollection services, Func<string, string?> environment)
    {
        var anthropic = environment("AW_SINDRI_PROXY_ANTHROPIC");
        var openai = environment("AW_SINDRI_PROXY_OPENAI");
        if (anthropic is null && openai is null)
        {
            return;
        }

        if (!decimal.TryParse(environment("AW_SINDRI_PROXY_DAILY_USD"), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var cap) || cap <= 0 || cap > 1_000_000m)
        {
            throw new InvalidOperationException("SND-QUOTA-002 Set AW_SINDRI_PROXY_DAILY_USD to a positive daily budget.");
        }

        var pointers = new Dictionary<string, SecretPointer>(StringComparer.Ordinal);
        Add(pointers, "anthropic", anthropic);
        Add(pointers, "openai", openai);
        _ = services.AddSingleton(sp => new TelemetryDatabase(Path.Combine(sp.GetRequiredService<LauncherOptions>().Home, "telemetry.db"), cap))
            .AddSingleton(static _ => new HttpMessageInvoker(new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseProxy = false,
                UseCookies = false,
                ConnectTimeout = TimeSpan.FromSeconds(5),
            }))
            .AddSingleton(sp => new LlmProxyService(sp.GetRequiredService<ILaunchFiles>(), sp.GetRequiredService<TelemetryDatabase>(),
                sp.GetRequiredService<HttpMessageInvoker>(), Reader(pointers, sp.GetRequiredService<ILaunchSecrets>(), sp.GetRequiredService<IConnectionSecrets>()),
                sp.GetRequiredService<ILogger<LlmProxyService>>()))
            .AddSingleton(sp => new ProxyListener(sp.GetRequiredService<LauncherOptions>(), sp.GetRequiredService<LlmProxyService>(), sp.GetRequiredService<TelemetryDatabase>(), pointers))
            .AddHostedService(static sp => sp.GetRequiredService<ProxyListener>());
    }

    private static void Add(Dictionary<string, SecretPointer> pointers, string provider, string? value)
    {
        if (value is null)
        {
            return;
        }

        var parsed = SecretPointer.Parse(value);
        if (parsed.IsError)
        {
            throw new InvalidOperationException("SND-QUOTA-002 Invalid proxy connection pointer.");
        }

        pointers.Add(provider, parsed.Value);
    }

    private static Func<string, string, CancellationToken, Task<string?>> Reader(Dictionary<string, SecretPointer> pointers,
        ILaunchSecrets launches, IConnectionSecrets credentials) => (launch, provider, _) =>
    {
        if (!pointers.TryGetValue(provider, out var pointer) ||
            !launches.For(LaunchId.From(launch)).ContainsKey(LauncherOptions.ProxyVariable(provider)))
        {
            return Task.FromResult<string?>(null);
        }

        var result = credentials.Read(pointer);
        return Task.FromResult(result.IsSuccess && !(result.Value.ExpiresAt <= DateTimeOffset.UtcNow) ? result.Value.AccessToken : null);
    };

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var ready = await database.InitializeAsync(DateTimeOffset.UtcNow, cancellationToken).ConfigureAwait(false);
        var builder = LoopbackBinding.CreateBuilder();
        _ = builder.Logging.ClearProviders();
        _ = builder.WebHost.ConfigureKestrel(static server => server.Listen(IPAddress.Loopback, 0));
        _app = builder.Build();
        _app.Run(context => Dispatch(context, proxy, ready.IsSuccess));
        await _app.StartAsync(cancellationToken).ConfigureAwait(false);
        var port = new Uri(_app.Urls.Single()).Port;
        options.ProxyPort = provider => pointers.ContainsKey(provider) ? port : null;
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
