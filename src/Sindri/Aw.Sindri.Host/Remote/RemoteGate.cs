using System.Globalization;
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
/// <item>GET of the page's files under /app goes on with no device. POST /app/pair goes on with no device after the marker header and the 10-a-minute cap (429 SND-REMOTE-005).</item>
/// <item>Every other route needs a device credential that is known and not revoked: 'Authorization: Bearer', the app's 'X-Sindri-Token' header, or this install's device cookie. Else 401 SND-REMOTE-001.</item>
/// <item>A cookie may write or open a socket only with this page's Origin; a header credential needs none (a native client has no Origin). A cookie write also needs (the marker header a form can't send): else 403 SND-REMOTE-003.</item>
/// <item>A route that isn't on the allow list (<see cref="RemoteRoutes"/>) is refused: 403 SND-AUTH-002. A route added later is closed until someone lists it.</item>
/// <item>The connection registers for cancellation, THEN the device's revoke mark is read again (R5-03; specs/tla/RemotePairing): a revoke on either side of that read ends it.</item>
/// </list>
/// The credential is never logged. A plain http cookie can't be 'Secure' (Safari drops those on http://localhost), so it is HttpOnly, SameSite=Strict and host-only.
/// </summary>
internal static partial class RemoteGate
{
    /// <summary>Where the page and the pairing exchange live.</summary>
    internal const string AppPath = "/app";

    private const string PairPath = AppPath + "/pair";
    private const string SessionPath = AppPath + "/session";
    private const string Bearer = "Bearer ";

    private static readonly object _callerKey = new();
    private static readonly object _browserKey = new();
    private static readonly TimeSpan _touchEvery = TimeSpan.FromMinutes(1);
    private static readonly string[] _callerHeaders =
        [SindriHeaders.Caller, SindriHeaders.Terminal, SindriHeaders.Client, SindriHeaders.Repo, SindriHeaders.Launch, SindriHeaders.LaunchSecret, SindriHeaders.Token];

    /// <summary>The caller the gate decided for a request on the remote port, or null for a request on Sindri's own port.</summary>
    internal static CallerContext? Caller(HttpContext context) => context.Items.TryGetValue(_callerKey, out var caller) ? caller as CallerContext : null;

    /// <summary>Whether the request came from a page (it carried an Origin): a page gets its credential as a cookie, never in a body its scripts can read.</summary>
    internal static bool FromBrowser(HttpContext context) => context.Items.ContainsKey(_browserKey);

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

        var (credential, cookie) = await Credential(request, store, context.RequestAborted).ConfigureAwait(false);   // read before the caller headers are dropped
        foreach (var header in _callerHeaders)
        {
            _ = request.Headers.Remove(header);
        }

        if (origin is not null)
        {
            context.Items[_browserKey] = true;
            _ = request.Headers.Remove("Origin");   // checked above; the command routes behind refuse any Origin, which is right for Sindri's own port
        }

        Harden(context.Response);
        var ids = services.GetRequiredService<IIdGenerator>();
        if (IsPage(method, path))
        {
            context.Items[_callerKey] = CallerContext.Remote(device: null, ids);
            await next(context).ConfigureAwait(false);
            return;
        }

        var marked = request.Headers.TryGetValue(RemoteRequestRules.MarkerHeader, out var marker) && string.Equals(marker.ToString(), RemoteRequestRules.MarkerValue, StringComparison.Ordinal);
        if (HttpMethods.IsPost(method) && string.Equals(path, PairPath, StringComparison.Ordinal))
        {
            await Pair(context, next, log, marked).ConfigureAwait(false);
            return;
        }

        var found = credential is null ? null : (await store.FindByToken(RemoteSecrets.Hash(credential), context.RequestAborted).ConfigureAwait(false)).Match(static d => d, static _ => null);
        if (found is not { Live: true } device)
        {
            await Refuse(context, log, SindriErrors.RemoteUnauthorized.Code, StatusCodes.Status401Unauthorized,
                "This device isn't paired, or was revoked (fix: on the host run 'sindri remote pair', then pair again on the page under /app)").ConfigureAwait(false);
            return;
        }

        var upgrade = context.WebSockets.IsWebSocketRequest;
        if (cookie && RemoteRequestRules.CookieNeedsOrigin(method, upgrade) && (origin is null || !(marked || upgrade)))
        {
            await Refuse(context, log, SindriErrors.RemoteOriginRefused.Code, StatusCodes.Status403Forbidden,
                "A write with the device cookie needs this page's Origin and the header 'X-Sindri-Remote: 1' (fix: send it from the page under /app)").ConfigureAwait(false);
            return;
        }

        if (!services.GetRequiredService<RemoteRoutes>().Allows(context.GetEndpoint(), method))
        {
            await Refuse(context, log, SindriErrors.AuthRefused.Code, StatusCodes.Status403Forbidden,
                "This route isn't open to a paired device: it reaches boards, what needs you, the wall, the open-PR radar and Linear (fix: run it on the host)").ConfigureAwait(false);
            return;
        }

        await Run(context, next, log, device).ConfigureAwait(false);
    }

    private static async Task Pair(HttpContext context, RequestDelegate next, ILogger log, bool marked)
    {
        if (!marked)
        {
            await Refuse(context, log, SindriErrors.RemoteOriginRefused.Code, StatusCodes.Status403Forbidden,
                "Pairing needs the header 'X-Sindri-Remote: 1' (fix: pair from the page under /app)").ConfigureAwait(false);
            return;
        }

        if (context.RequestServices.GetRequiredService<RemotePairLimiter>().Take() is { } wait)
        {
            var seconds = Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds));
            context.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
            await Refuse(context, log, SindriErrors.RemotePairRateLimited.Code, StatusCodes.Status429TooManyRequests,
                string.Create(CultureInfo.InvariantCulture, $"Too many pairing attempts: {RemotePairLimiter.PerMinute} a minute (fix: wait {seconds} seconds, then try once with the code on the host's screen)")).ConfigureAwait(false);
            return;
        }

        context.Items[_callerKey] = CallerContext.Remote(device: null, context.RequestServices.GetRequiredService<IIdGenerator>());
        await next(context).ConfigureAwait(false);
    }

    private static async Task Run(HttpContext context, RequestDelegate next, ILogger log, PairedDevice device)
    {
        var services = context.RequestServices;
        var store = services.GetRequiredService<IPairedDeviceStore>();
        using var connection = services.GetRequiredService<RemoteConnections>().Register(device.Id);
        // why: register first, read the revoke mark second. A revoke that committed before this read is seen here; one that commits after it finds the registration and cancels it
        var live = await store.IsLive(device.Id, context.RequestAborted).ConfigureAwait(false);
        var state = await store.State(context.RequestAborted).ConfigureAwait(false);
        if (live.IsError || !live.Value || state.IsError || !state.Value.Enabled)
        {
            await Refuse(context, log, SindriErrors.RemoteUnauthorized.Code, StatusCodes.Status401Unauthorized,
                "This device was revoked, or remote access was turned off (fix: on the host run 'sindri remote status')").ConfigureAwait(false);
            return;
        }

        if (services.GetRequiredService<RemoteLastSeen>().Due(device.Id, _touchEvery))
        {
            _ = await store.Touch(device.Id, context.RequestAborted).ConfigureAwait(false);
        }

        context.Items[_callerKey] = CallerContext.Remote(device.Id, services.GetRequiredService<IIdGenerator>());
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
            LogClosed(log, context.Request.Method, context.Request.Path.Value ?? string.Empty, device.Id.Value);
        }
    }

    private static bool IsPage(string method, string path) =>
        (HttpMethods.IsGet(method) || HttpMethods.IsHead(method))
        && (string.Equals(path, AppPath, StringComparison.Ordinal) || path.StartsWith(AppPath + "/", StringComparison.Ordinal))
        && !string.Equals(path, SessionPath, StringComparison.Ordinal);

    // why: the header wins: a native client sets it on purpose, a cookie rides along on its own
    private static async ValueTask<(string? Value, bool Cookie)> Credential(HttpRequest request, IPairedDeviceStore store, CancellationToken cancellationToken)
    {
        var authorization = request.Headers.Authorization.ToString();
        if (authorization.StartsWith(Bearer, StringComparison.OrdinalIgnoreCase) && authorization.Length > Bearer.Length)
        {
            return (authorization[Bearer.Length..].Trim(), false);
        }

        // the desktop app sends the device's credential where it sends the per-start one on Sindri's own port
        if (request.Headers.TryGetValue(SindriHeaders.Token, out var header) && header.ToString() is { Length: > 0 } sent)
        {
            return (sent, false);
        }

        var install = await store.InstallKey(cancellationToken).ConfigureAwait(false);
        return install.IsSuccess && request.Cookies.TryGetValue(RemoteRequestRules.CookieNameFor(install.Value), out var cookie) && !string.IsNullOrEmpty(cookie) ? (cookie, true) : (null, false);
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
