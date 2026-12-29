using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Host.Listeners;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace Aw.Sindri.Host.Executor;

/// <summary>
/// The Executor layer inside serve: an HTTPS listener on 127.0.0.1 that answers POST /mcp for a session's bearer, and the broker
/// socket that hands those bearers out. It starts only when the layer is turned on (<see cref="ExecutorSettings.Enabled"/>), once the
/// control plane listens; a port that is taken is logged and leaves serve running without it.
/// </summary>
internal sealed partial class ExecutorService(IServiceProvider services, ExecutorSettings settings, TimeProvider clock, ILogger<ExecutorService> log)
    : IHostedService, IAsyncDisposable, IDisposable
{
    private const long MaxBody = 1024 * 1024;
    private const string Scheme = "Bearer ";
    private static readonly HttpClient _upstream = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false }) { Timeout = TimeSpan.FromMinutes(2) };
    private readonly CancellationTokenSource _stop = new();
    private Task _started = Task.CompletedTask;
    private WebApplication? _app;
    private Socket? _listener;
    private X509Certificate2? _server;
    private int _disposed;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (settings.Enabled && services.GetService<IHostApplicationLifetime>() is { } lifetime)
        {
            _ = lifetime.ApplicationStarted.Register(() => _started = Start());
        }

        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_disposed != 0)
        {
            return;
        }

        await _stop.CancelAsync().ConfigureAwait(false);
        await _started.ConfigureAwait(false);
        if (_listener is not null)
        {
            _listener.Dispose();
            _listener = null;
            File.Delete(settings.SocketPath);
        }

        if (_app is { } app)
        {
            _app = null;
            await app.StopAsync(cancellationToken).ConfigureAwait(false);
            await app.DisposeAsync().ConfigureAwait(false);
        }
    }

    public void Dispose() => Release();

    public async ValueTask DisposeAsync()
    {
        await StopAsync(CancellationToken.None).ConfigureAwait(false);
        Release();
    }

    private void Release()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        _listener?.Dispose();
        (_app as IDisposable)?.Dispose();
        _server?.Dispose();
        _stop.Dispose();
    }

    private async Task Start()
    {
        try
        {
            var control = services.GetService<IServer>()?.Features.Get<IServerAddressesFeature>()?.Addresses
                .Select(static a => new Uri(a.Replace("*", "127.0.0.1", StringComparison.Ordinal)).Port).FirstOrDefault() ?? 0;
            if (control <= 0 || OperatingSystem.IsWindows())
            {
                LogOff(log, "the control plane's port is unknown, or this is Windows");
                return;
            }

            var (authority, server) = ExecutorCertificates.Create(clock.GetUtcNow());
            _server = server;
            var sessions = new ExecutorSessions(clock);
            await Listen(server, sessions, new ExecutorMcp(_upstream, control)).ConfigureAwait(false);

            // the socket comes last: a connection to it means the listener is up too
            var broker = new ExecutorBroker(authority, sessions, services.GetRequiredService<IRepoLocator>(), services.GetRequiredService<IApprovedProfile>());
            OpenBrokerSocket(broker);
            LogOn(log, settings.Port);
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or SocketException or UnauthorizedAccessException or OperationCanceledException or CryptographicException)
        {
            LogOff(log, e.Message);
        }
    }

    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    private void OpenBrokerSocket(ExecutorBroker broker)
    {
        _ = Directory.CreateDirectory(settings.Folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        File.Delete(settings.SocketPath);
        _listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        _listener.Bind(new UnixDomainSocketEndPoint(settings.SocketPath));
        File.SetUnixFileMode(settings.SocketPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        _listener.Listen();
        _ = broker.Accept(_listener, _stop.Token);
    }

    private async Task Listen(X509Certificate2 server, ExecutorSessions sessions, ExecutorMcp mcp)
    {
        var builder = LoopbackBuilder.Create();
        _ = builder.WebHost.ConfigureKestrel(k =>
        {
            k.Limits.MaxRequestBodySize = MaxBody;
            k.Listen(IPAddress.Loopback, settings.Port, o => o.UseHttps(server));
        });
        _ = builder.Logging.ClearProviders();
        _app = builder.Build();
        _app.Run(context => Answer(context, sessions, mcp));
        await _app.StartAsync(_stop.Token).ConfigureAwait(false);
    }

    private async Task Answer(HttpContext context, ExecutorSessions sessions, ExecutorMcp mcp)
    {
        var request = context.Request;
        var host = string.Create(CultureInfo.InvariantCulture, $"127.0.0.1:{settings.Port}");
        if (!string.Equals(request.Host.Value, host, StringComparison.Ordinal) || request.Headers.ContainsKey("Origin"))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        if (!HttpMethods.IsPost(request.Method) || !string.Equals(request.Path.Value, "/mcp", StringComparison.Ordinal))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        var authorization = request.Headers.Authorization.ToString();
        if (!authorization.StartsWith(Scheme, StringComparison.Ordinal) || sessions.RepoOf(authorization[Scheme.Length..]) is not { } repo)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        var reply = await Reply(context, mcp, repo).ConfigureAwait(false);
        if (reply is null)
        {
            context.Response.StatusCode = StatusCodes.Status202Accepted;
            return;
        }

        context.Response.ContentType = "application/json";
        await context.Response.WriteAsync(reply.ToJsonString(), context.RequestAborted).ConfigureAwait(false);
    }

    // null: a notification, which gets no body back
    private static async Task<JsonObject?> Reply(HttpContext context, ExecutorMcp mcp, string repo)
    {
        try
        {
            var body = await JsonNode.ParseAsync(context.Request.Body, documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false }, cancellationToken: context.RequestAborted).ConfigureAwait(false);
            return body is JsonObject frame
                ? await mcp.Handle(frame, repo, context.RequestAborted).ConfigureAwait(false)
                : ExecutorMcp.Error(id: null, -32600, "the request is not a JSON-RPC object");
        }
        catch (JsonException)
        {
            return ExecutorMcp.Error(id: null, -32700, "Invalid JSON");
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The Executor listener is on 127.0.0.1:{Port}")]
    private static partial void LogOn(ILogger logger, int port);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The Executor layer is turned on but did not start: {Reason}")]
    private static partial void LogOff(ILogger logger, string reason);
}
