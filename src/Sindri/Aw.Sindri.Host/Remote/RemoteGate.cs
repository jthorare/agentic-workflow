using Aw.Kernel.Ids;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Host.Remote;

/// <summary>
/// The remote port's gate (boards PR 13, issue 5561). A request that arrived on the remote port never reaches the caller headers Sindri's own port trusts:
/// this decides who it is, in one fixed order, and refuses everything else.
/// <list type="number">
/// <item>Remote access is off: 503 SND-REMOTE-004.</item>
/// <item>The Host isn't a loopback name: 400 SND-REMOTE-003 (a rebound DNS name still sends its own Host).</item>
/// <item>An Origin that isn't this page's own, or a cross-site fetch: 403 SND-REMOTE-003 (another page on localhost has another port, so another Origin).</item>
/// <item>The X-Sindri-* caller headers are dropped: nothing a client sends names its class.</item>
/// <item>A route marked <see cref="RemoteOpen"/> (the page's files, the readiness answer) goes on with no device. The pairing exchange goes on with no device after the marker header.</item>
/// <item>Every other route needs a device credential in a header, 'Authorization: Bearer' or the app's 'X-Sindri-Token', that is known, not revoked and used within 30 days: else 401 SND-REMOTE-001. A WebSocket from a page, which can set no header, offers a one-use ticket as a subprotocol instead (<see cref="RemoteTickets"/>).</item>
/// <item>A route that isn't on the allow list (<see cref="RemoteRoutes"/>) is refused: 403 SND-AUTH-002. A route added later is closed until someone lists it.</item>
/// <item>The connection registers for cancellation, THEN the device's revoke mark is read again (R5-03; specs/tla/RemotePairing): a revoke on either side of that read ends it.</item>
/// </list>
/// The credential is never logged and never a cookie: a cookie is sent to every port of 127.0.0.1 on the client, so another local server there would receive it.
/// Every route decision reads the routed endpoint's metadata, never the raw path.
/// </summary>
internal static partial class RemoteGate
{
    /// <summary>Where the page and the pairing exchange live.</summary>
    internal const string AppPath = "/app";

    private const string Bearer = "Bearer ";

    private static readonly object _callerKey = new();
    private static readonly TimeSpan _touchEvery = TimeSpan.FromMinutes(1);
    private static readonly string[] _callerHeaders =
        [SindriHeaders.Caller, SindriHeaders.Terminal, SindriHeaders.Client, SindriHeaders.Repo, SindriHeaders.Launch, SindriHeaders.LaunchSecret, SindriHeaders.Token];

    /// <summary>The caller the gate decided for a request on the remote port, or null for a request on Sindri's own port.</summary>
    internal static CallerContext? Caller(HttpContext context) => context.Items.TryGetValue(_callerKey, out var caller) ? caller as CallerContext : null;

    internal static WebApplication UseRemoteGate(this WebApplication app)
    {
        _ = app.Use(Invoke);
        return app;
    }

    private static async Task Invoke(HttpContext context, RequestDelegate next)
    {
        var services = context.RequestServices;
        var listener = services.GetRequiredService<IRemoteListener>();
        if (context.Connection.LocalPort != listener.Port || !services.GetRequiredService<RemoteEndpointSource>().EverOpened)
        {
            await next(context).ConfigureAwait(false);   // Sindri's own port: nothing here applies
            return;
        }

        var request = context.Request;
        var (method, path) = (request.Method, request.Path.Value ?? string.Empty);
        var log = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(RemoteGate));
        var store = services.GetRequiredService<IPairedDeviceStore>();
        var state = await store.State(context.RequestAborted).ConfigureAwait(false);
        if (state.IsError || !state.Value.Enabled)
        {
            await Refuse(context, log, SindriErrors.RemoteOff.Code, StatusCodes.Status503ServiceUnavailable, "Remote access is off (fix: on the host run 'sindri remote on')").ConfigureAwait(false);
            return;
        }

        if (!RemoteRequestRules.HostAllowed(request.Host.Value))
        {
            await Refuse(context, log, SindriErrors.RemoteOriginRefused.Code, StatusCodes.Status400BadRequest,
                "The Host header isn't 127.0.0.1 or localhost (fix: open the address 'sindri remote status' prints, through the ssh tunnel)").ConfigureAwait(false);
            return;
        }

        var origin = request.Headers.TryGetValue("Origin", out var origins) ? origins.ToString() : null;
        var fetchSite = request.Headers.TryGetValue("Sec-Fetch-Site", out var sites) ? sites.ToString() : null;
        if (!RemoteRequestRules.OriginAllowed(origin, request.Host.Value ?? string.Empty) || !RemoteRequestRules.FetchSiteAllowed(fetchSite))
        {
            await Refuse(context, log, SindriErrors.RemoteOriginRefused.Code, StatusCodes.Status403Forbidden,
                "The request comes from another page (fix: use the page this port serves under /app)").ConfigureAwait(false);
            return;
        }

        var credential = Credential(request);   // read before the caller headers are dropped
        foreach (var header in _callerHeaders)
        {
            _ = request.Headers.Remove(header);
        }

        _ = request.Headers.Remove("Origin");   // checked above; the command routes behind refuse any Origin, which is right for Sindri's own port
        Harden(context.Response);
        var ids = services.GetRequiredService<IIdGenerator>();
        var endpoint = context.GetEndpoint();
        if (endpoint?.Metadata.GetMetadata<RemoteOpen>() is { } open)
        {
            var marked = request.Headers.TryGetValue(RemoteRequestRules.MarkerHeader, out var marker) && string.Equals(marker.ToString(), RemoteRequestRules.MarkerValue, StringComparison.Ordinal);
            if (open.IsPairing && !marked)
            {
                await Refuse(context, log, SindriErrors.RemoteOriginRefused.Code, StatusCodes.Status403Forbidden,
                    "Pairing needs the header 'X-Sindri-Remote: 1' (fix: pair from the page under /app)").ConfigureAwait(false);
                return;
            }

            context.Items[_callerKey] = CallerContext.Remote(device: null, ids);
            await next(context).ConfigureAwait(false);
            return;
        }

        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        DeviceId? device;
        if (credential is null)
        {
            device = Ticket(context, services.GetRequiredService<RemoteTickets>());
        }
        else
        {
            var found = await store.FindByToken(RemoteSecrets.Hash(credential), context.RequestAborted).ConfigureAwait(false);
            device = found.IsSuccess && found.Value is { } row && row.LiveAt(now) ? row.Id : null;
        }

        if (device is not { } known)
        {
            await Refuse(context, log, SindriErrors.RemoteUnauthorized.Code, StatusCodes.Status401Unauthorized,
                "This device isn't paired, was revoked, or wasn't used for 30 days (fix: on the host run 'sindri remote pair', then pair again)").ConfigureAwait(false);
            return;
        }

        if (!services.GetRequiredService<RemoteRoutes>().Allows(endpoint, method))
        {
            await Refuse(context, log, SindriErrors.AuthRefused.Code, StatusCodes.Status403Forbidden,
                "This route isn't open to a paired device: it reaches boards, what needs you, the wall, the open-PR radar and Linear (fix: run it on the host)").ConfigureAwait(false);
            return;
        }

        await Run(context, next, log, known).ConfigureAwait(false);
    }

    // A page's WebSocket: the ticket is one of the subprotocols it offers. It is used up here, taken off the request (the route behind knows no subprotocol), and the
    // handshake answers 'sindri', because a browser drops a socket whose server picked none of the protocols it offered.
    private static DeviceId? Ticket(HttpContext context, RemoteTickets tickets)
    {
        var request = context.Request;
        if (!(request.Headers.TryGetValue("Upgrade", out var upgrades) && upgrades.ToString().Contains("websocket", StringComparison.OrdinalIgnoreCase))
            || !request.Headers.TryGetValue("Sec-WebSocket-Protocol", out var offered))
        {
            return null;
        }

        var ticket = offered.ToString().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault(static p => p.StartsWith(RemoteRequestRules.TicketProtocolPrefix, StringComparison.Ordinal));
        if (ticket is null || tickets.Redeem(ticket[RemoteRequestRules.TicketProtocolPrefix.Length..], request.Path.Value ?? string.Empty) is not { } device)
        {
            return null;
        }

        _ = request.Headers.Remove("Sec-WebSocket-Protocol");
        context.Response.OnStarting(static state =>
        {
            var response = (HttpResponse)state;
            if (response.StatusCode == StatusCodes.Status101SwitchingProtocols)
            {
                response.Headers["Sec-WebSocket-Protocol"] = RemoteRequestRules.SocketProtocol;
            }

            return Task.CompletedTask;
        }, context.Response);
        return device;
    }

    private static async Task Run(HttpContext context, RequestDelegate next, ILogger log, DeviceId device)
    {
        var services = context.RequestServices;
        var store = services.GetRequiredService<IPairedDeviceStore>();
        using var connection = services.GetRequiredService<RemoteConnections>().Register(device);
        // why: register first, read the revoke mark second. A revoke that committed before this read is seen here; one that commits after it finds the registration and cancels it
        var live = await store.IsLive(device, context.RequestAborted).ConfigureAwait(false);
        var state = await store.State(context.RequestAborted).ConfigureAwait(false);
        if (live.IsError || !live.Value || state.IsError || !state.Value.Enabled)
        {
            await Refuse(context, log, SindriErrors.RemoteUnauthorized.Code, StatusCodes.Status401Unauthorized,
                "This device was revoked, its pairing ran out, or remote access was turned off (fix: on the host run 'sindri remote status')").ConfigureAwait(false);
            return;
        }

        if (services.GetRequiredService<RemoteLastSeen>().Due(device, _touchEvery))
        {
            _ = await store.Touch(device, context.RequestAborted).ConfigureAwait(false);
        }

        context.Items[_callerKey] = CallerContext.Remote(device, services.GetRequiredService<IIdGenerator>());
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, connection.Token);
        context.RequestAborted = linked.Token;
        // why: a stream or a socket may not look at its token for a long time, so a revoke also drops the connection under it
        using var abort = connection.Token.Register(static state => ((HttpContext)state!).Abort(), context);
        try
        {
            await next(context).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (connection.Token.IsCancellationRequested)
        {
            LogClosed(log, context.Request.Method, context.Request.Path.Value ?? string.Empty, device.Value);
        }
    }

    // why: a header only. A native client sets it on purpose; a page reads its credential from its own storage and sets it on each fetch
    private static string? Credential(HttpRequest request)
    {
        var authorization = request.Headers.Authorization.ToString();
        if (authorization.StartsWith(Bearer, StringComparison.OrdinalIgnoreCase) && authorization.Length > Bearer.Length)
        {
            return authorization[Bearer.Length..].Trim();
        }

        // the desktop app sends the device's credential where it sends the per-start one on Sindri's own port
        return request.Headers.TryGetValue(SindriHeaders.Token, out var header) && header.ToString() is { Length: > 0 } sent ? sent : null;
    }

    private static void Harden(HttpResponse response)
    {
        response.Headers.XContentTypeOptions = "nosniff";
        response.Headers.XFrameOptions = "DENY";
        response.Headers["Referrer-Policy"] = "no-referrer";
        response.Headers["Cross-Origin-Resource-Policy"] = "same-origin";
        response.Headers.CacheControl = "no-store";
    }

    private static Task Refuse(HttpContext context, ILogger log, string code, int status, string detail)
    {
        LogRefused(log, code, context.Request.Method, context.Request.Path.Value ?? string.Empty, status);
        return ApiProblems.Write(context, code, status, detail);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Code} remote {Method} {Path} refused with {Status}")]
    private static partial void LogRefused(ILogger logger, string code, string method, string path, int status);

    [LoggerMessage(Level = LogLevel.Information, Message = "remote {Method} {Path} of {Device} ended: the device was revoked or remote access was turned off")]
    private static partial void LogClosed(ILogger logger, string method, string path, string device);
}
