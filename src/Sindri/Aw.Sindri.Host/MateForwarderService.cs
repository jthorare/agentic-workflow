using Aw.Sindri.Contracts.Routes;
using System.Net;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Host.Listeners;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;

namespace Aw.Sindri.Host;

/// <summary>
/// The Mate forwarder (<see cref="IMateForwarder"/>): a second, tiny Kestrel on a free loopback port. It answers one route, POST /sindri/mate/mcp. For every other path it answers 404, for another method 405, for a request
/// with an Origin 403, and with no Mate launch 503. A call it passes goes to the control plane's own /sindri/mate/mcp with the Mate launch's id and secret added; every inbound X-Sindri-* header, the Authorization header
/// and cookies are dropped, so the Mate cannot name another caller or launch. The secret never leaves this process and the Mate never sees it.
/// </summary>
/// <param name="services">The host's services; the control plane's own server is asked for when the listener starts, because a command-line process has none.</param>
/// <param name="launch">The Mate launch whose secret the forwarder adds.</param>
/// <param name="clock">The clock of <see cref="StartLimit"/>.</param>
/// <param name="log">The log.</param>
internal sealed partial class MateForwarderService(IServiceProvider services, IMateLaunch launch, TimeProvider clock, ILogger<MateForwarderService> log) : IMateForwarder, IHostedService, IAsyncDisposable, IDisposable
{
    private const long MaxBody = 1024 * 1024;
    private static readonly string[] _passed = ["Content-Type", "Accept", "MCP-Protocol-Version"];
    private static readonly HttpClient _upstream = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false }) { Timeout = TimeSpan.FromMinutes(2) };
    private readonly SemaphoreSlim _gate = new(1, 1);
    private int _disposed;
    private WebApplication? _app;
    public LaunchId? Launch => launch.Current?.Launch;

    public int? Port { get; private set; }

    /// <summary>How long one start of the listener may take. It normally takes well under a second.</summary>
    internal static TimeSpan StartLimit { get; } = TimeSpan.FromSeconds(20);

    /// <summary>Makes the listener's builder; a test puts one here that gets stuck.</summary>
    internal Func<WebApplicationBuilder> NewBuilder { get; init; } = LoopbackBuilder.Create;

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public async Task StopAsync(CancellationToken cancellationToken) => await Stop().ConfigureAwait(false);

    // a container disposed with Dispose() (a test scope, a command-line host) finds this one: the listener's host stops itself when it is disposed
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        var app = _app;
        (_app, Port) = (null, null);
        (app as IDisposable)?.Dispose();
        _gate.Dispose();
    }

    public async ValueTask DisposeAsync()
    {
        // the container registers this one instance twice (the port and the hosted service), so it may dispose it twice
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        await Stop().ConfigureAwait(false);
        _gate.Dispose();
    }

    public async ValueTask<Result<int>> EnsureStarted(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (Port is { } running)
            {
                return running;
            }

            if (ControlPort() is not { } control)
            {
                return SindriErrors.MateForwarderDown.With("the control plane's own port is not known yet");
            }

            var listening = await ListenInTime(control, cancellationToken).ConfigureAwait(false);
            if (listening.IsError)
            {
                return listening.Error;
            }

            var (app, bound) = listening.Value;
            (_app, Port) = (app, bound);
            LogStarted(log, bound);
            return bound;
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or System.Net.Sockets.SocketException or OperationCanceledException)
        {
            return SindriErrors.MateForwarderDown.With(e.Message);
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    private async Task<Result<(WebApplication App, int Port)>> ListenInTime(int control, CancellationToken cancellationToken)
    {
        using var limit = new CancellationTokenSource(StartLimit, clock);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, cancellationToken);
        try
        {
            return await ListenApart(control, either.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return SindriErrors.MateForwarderDown.With(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"its listener did not start within {StartLimit.TotalSeconds:0} s"));
        }
    }

    // On a thread of its own: a start stuck in work that no token ends (issue 7149) must give the turn back, so the next start can try again.
    // It outlives this call only after its token is cancelled, so it starts no listener any more.
    private async Task<Result<(WebApplication App, int Port)>> ListenApart(int control, CancellationToken cancellationToken)
    {
        var listening = Task.Run(() => Listen(control, cancellationToken), CancellationToken.None);
        try
        {
            return await listening.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            _ = DisposeLate(listening);
            throw;
        }
    }

    // Nobody waits for this listener any more: one that came up in the same moment is closed again.
    private static async Task DisposeLate(Task<Result<(WebApplication App, int Port)>> listening)
    {
        await ((Task)listening).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if (listening.IsCompletedSuccessfully && await listening.ConfigureAwait(false) is { IsError: false } late)
        {
            await late.Value.App.DisposeAsync().ConfigureAwait(false);
        }
    }

    private async Task<Result<(WebApplication App, int Port)>> Listen(int control, CancellationToken cancellationToken)
    {
        var builder = NewBuilder();
        _ = builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, 0));
        _ = builder.Logging.ClearProviders();
        var app = builder.Build();
        app.Run(context => Handle(context, control));
        try
        {
            await app.StartAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await app.DisposeAsync().ConfigureAwait(false);   // why: a failed or cancelled start must not leave a half-started listener behind
            throw;
        }

        var bound = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()?.Addresses.Select(static a => new Uri(a).Port).FirstOrDefault() ?? 0;
        if (bound != 0)
        {
            return (app, bound);
        }

        await app.StopAsync(CancellationToken.None).ConfigureAwait(false);
        await app.DisposeAsync().ConfigureAwait(false);
        return SindriErrors.MateForwarderDown.With("the forwarder's listener reported no port");
    }

    private async Task Stop()
    {
        await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            if (_app is { } app)
            {
                (_app, Port) = (null, null);
                await app.StopAsync(CancellationToken.None).ConfigureAwait(false);
                await app.DisposeAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    private int? ControlPort() =>
        services.GetService<IServer>()?.Features.Get<IServerAddressesFeature>()?.Addresses.Select(static a => new Uri(a.Replace("*", "127.0.0.1", StringComparison.Ordinal)).Port).FirstOrDefault() is { } port and > 0 ? port : null;

    private async Task Handle(HttpContext context, int control)
    {
        var request = context.Request;
        var path = request.Path.Value?.TrimEnd('/') ?? string.Empty;
        if (!string.Equals(path, MateSession.McpPath, StringComparison.Ordinal))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        if (!HttpMethods.IsPost(request.Method))
        {
            context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
            context.Response.Headers.Allow = "POST";
            return;
        }

        if (request.Headers.ContainsKey("Origin"))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        if (launch.Current is not { } credentials)
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await context.Response.WriteAsync("SND-MATE-001 no Mate launch is open (fix: sindri mate restart)", context.RequestAborted).ConfigureAwait(false);
            return;
        }

        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
        {
            limit.MaxRequestBodySize = MaxBody;
        }

        await Pass(context, control, credentials).ConfigureAwait(false);
    }

    /// <summary>
    /// The request the control plane gets: the caller's body and only Content-Type, Accept and MCP-Protocol-Version, then the Mate launch id and secret as the forwarder's own.
    /// Authorization, cookies and every X-Sindri-* the caller sent are dropped, so a caller can neither borrow a human's token nor forge a launch.
    /// </summary>
    internal static HttpRequestMessage Build(HttpRequest request, int control, MateCredentials credentials)
    {
        var forwarded = new HttpRequestMessage(HttpMethod.Post, new Uri(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"http://127.0.0.1:{control}{MateSession.McpPath}")))
        {
            Content = new StreamContent(request.Body),
        };
        foreach (var name in _passed)
        {
            if (request.Headers.TryGetValue(name, out var value))
            {
                string[] values = [.. value.OfType<string>()];
                _ = forwarded.Content.Headers.TryAddWithoutValidation(name, values) || forwarded.Headers.TryAddWithoutValidation(name, values);
            }
        }

        forwarded.Headers.Add(SindriHeaders.Launch, credentials.Launch.Value);
        forwarded.Headers.Add(SindriHeaders.LaunchSecret, credentials.Secret.Value);
        return forwarded;
    }

    private static async Task Pass(HttpContext context, int control, MateCredentials credentials)
    {
        using var forwarded = Build(context.Request, control, credentials);
        HttpResponseMessage answer;
        try
        {
            answer = await _upstream.SendAsync(forwarded, HttpCompletionOption.ResponseHeadersRead, context.RequestAborted).ConfigureAwait(false);
        }
        catch (Exception e) when (e is HttpRequestException || (e is OperationCanceledException && !context.RequestAborted.IsCancellationRequested))
        {
            // an oversized body fails inside the upstream send: say 413 for that, 502 when the control plane did not answer
            var tooLarge = e.GetBaseException() is BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge };
            context.Response.StatusCode = tooLarge ? StatusCodes.Status413PayloadTooLarge : StatusCodes.Status502BadGateway;
            await context.Response.WriteAsync(tooLarge ? "SND-MATE-003 the request is over 1 MiB" : "SND-MATE-003 the control plane did not answer (fix: sindri mate restart)", context.RequestAborted).ConfigureAwait(false);
            return;
        }

        using (answer)
        {
            await Relay(context, answer).ConfigureAwait(false);
        }
    }

    private static async Task Relay(HttpContext context, HttpResponseMessage answer)
    {
        context.Response.StatusCode = (int)answer.StatusCode;
        if (answer.Content.Headers.ContentType is { } type)
        {
            context.Response.ContentType = type.ToString();
        }

        var body = await answer.Content.ReadAsStreamAsync(context.RequestAborted).ConfigureAwait(false);
        await using (body.ConfigureAwait(false))
        {
            await body.CopyToAsync(context.Response.Body, context.RequestAborted).ConfigureAwait(false);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The Mate forwarder listens on 127.0.0.1:{Port}")]
    private static partial void LogStarted(ILogger logger, int port);
}
