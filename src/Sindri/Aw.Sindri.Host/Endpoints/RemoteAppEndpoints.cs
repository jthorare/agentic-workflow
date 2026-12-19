using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Features.RemoteAccess;
using Aw.Sindri.Host.Remote;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// What the remote port serves under /app (boards PR 13): the page's files, the pairing exchange and "which device am I". <see cref="RemoteGate"/> decides
/// who may reach each; on Sindri's own port all of them answer 404 (SND-REMOTE-008).
/// <list type="bullet">
/// <item>GET /app, GET /app/{path}: a file of the page, open before pairing.</item>
/// <item>POST /app/pair {code, name?, transport?}: with 'X-Sindri-Remote: 1'. A page (it sent an Origin) gets the cookie 'sindri_device' and {deviceId, name}.
/// A native client asks for transport "bearer" and gets {deviceId, name, token} once; a page that asks for it is refused, so no script ever reads a credential.</item>
/// <item>GET /app/session: {deviceId, name} of the paired device behind the call.</item>
/// </list>
/// </summary>
internal static class RemoteAppEndpoints
{
    private const string BearerTransport = "bearer";
    private const string PageSecurityPolicy = "default-src 'self'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'";
    private static readonly TimeSpan _cookieLife = TimeSpan.FromDays(365);

    internal static WebApplication MapRemoteApp(this WebApplication app)
    {
        var group = app.MapGroup(RemoteGate.AppPath);
        _ = group.MapGet(string.Empty, static (HttpContext context, IService<GetRemoteAppAssetRequest, RemoteAppAsset> service, CancellationToken ct) => Asset(context, string.Empty, service, ct));
        _ = group.MapGet("/session", static async (HttpContext context, IService<GetRemoteSessionRequest, RemoteSessionResponse> service, CancellationToken ct) =>
            RemoteGate.Caller(context) is null
                ? ((Result<RemoteSessionResponse>)Core.SindriErrors.RemotePageNotFound.With("There is no such page here")).ToHttpResult()
                : (await service.Handle(new GetRemoteSessionRequest(), ct).ConfigureAwait(false)).ToHttpResult());
        _ = group.MapGet("/{**path}", static (HttpContext context, string path, IService<GetRemoteAppAssetRequest, RemoteAppAsset> service, CancellationToken ct) => Asset(context, path, service, ct));
        _ = group.MapPost("/pair", Pair).WithMetadata(CommandRouteMetadata.Instance);
        return app;
    }

    private static async Task<IResult> Asset(HttpContext context, string path, IService<GetRemoteAppAssetRequest, RemoteAppAsset> service, CancellationToken ct)
    {
        var asset = await service.Handle(new GetRemoteAppAssetRequest(path), ct).ConfigureAwait(false);
        if (asset.IsError)
        {
            return asset.ToHttpResult();
        }

        context.Response.Headers.ContentSecurityPolicy = PageSecurityPolicy;
        return TypedResults.Bytes(asset.Value.Body, asset.Value.ContentType);
    }

    private static async Task<IResult> Pair(HttpContext context, PairDeviceBody body, IService<PairDeviceRequest, PairDeviceResponse> service, CancellationToken ct)
    {
        if (RemoteGate.Caller(context) is null)
        {
            return ((Result<RemotePaired>)Core.SindriErrors.RemotePageNotFound.With("There is no such page here")).ToHttpResult();
        }

        var bearer = string.Equals(body.Transport, BearerTransport, StringComparison.Ordinal);
        if (bearer && RemoteGate.FromBrowser(context))
        {
            return ((Result<RemotePaired>)Core.SindriErrors.RemotePairRefused.With("A page pairs with the cookie, never with transport \"bearer\" (fix: leave 'transport' out)")).ToHttpResult();
        }

        var paired = await service.Handle(new PairDeviceRequest(body.Code, body.Name), ct).ConfigureAwait(false);
        if (paired.IsError)
        {
            return ((Result<RemotePaired>)paired.Error).ToHttpResult();
        }

        if (!bearer)
        {
            // why: no Secure (the page is plain http on loopback, and Safari drops Secure cookies there) and no Domain (host-only); SameSite=Strict keeps every other site from sending it
            context.Response.Cookies.Append(paired.Value.CookieName, paired.Value.Token,
                new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Strict, Secure = false, Path = "/", MaxAge = _cookieLife, IsEssential = true });
        }

        return TypedResults.Ok(new RemotePaired(paired.Value.DeviceId, paired.Value.Name, bearer ? paired.Value.Token : null));
    }
}
