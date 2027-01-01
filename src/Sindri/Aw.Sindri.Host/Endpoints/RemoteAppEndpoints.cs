using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Features.PhonePush;
using Aw.Sindri.Features.RemoteAccess;
using Aw.Sindri.Host.Remote;
using Aw.Sindri.Host.Statuses;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// What the remote port serves under /app (boards PR 13): the page's files, the pairing exchange and "which device am I". <see cref="RemoteGate"/> decides
/// who may reach each; on Sindri's own port all of them answer 404 (SND-REMOTE-008).
/// <list type="bullet">
/// <item>GET /app, GET /app/{path}: a file of the page, open before pairing.</item>
/// <item>POST /app/pair {code, name?}: with 'X-Sindri-Remote: 1'. Answers {deviceId, name, token} once; the client keeps the token and sends it in a header.</item>
/// <item>POST /app/ticket {path}: a one-use ticket for one WebSocket of the paired device behind the call.</item>
/// <item>GET /app/session: {deviceId, name} of the paired device behind the call.</item>
/// <item>PUT /app/push {token, environment, categories?}: stores the calling device's own Apple address for notifications. Answers {canSend}.</item>
/// <item>DELETE /app/push: forgets it. 204.</item>
/// </list>
/// </summary>
internal static class RemoteAppEndpoints
{
    private const string PageSecurityPolicy = "default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; img-src 'self'; manifest-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

    internal static WebApplication MapRemoteApp(this WebApplication app)
    {
        var group = app.MapGroup(RemoteGate.AppPath);
        _ = group.MapGet(string.Empty, Page).WithMetadata(RemoteOpen.Instance);
        _ = group.MapGet("/session", static async (HttpContext context, IService<GetRemoteSessionRequest, RemoteSessionResponse> service, CancellationToken ct) =>
            RemoteGate.Caller(context) is null
                ? ((Result<RemoteSessionResponse>)Core.SindriErrors.RemotePageNotFound.With("There is no such page here")).ToHttpResult()
                : (await service.Handle(new GetRemoteSessionRequest(), ct).ConfigureAwait(false)).ToHttpResult());
        _ = group.MapGet("/{**path}", Asset).WithMetadata(RemoteOpen.Instance);
        _ = group.MapPost("/pair", Pair).WithMetadata(CommandRouteMetadata.Instance, RemoteOpen.Pairing);
        _ = group.MapPost("/ticket", static async (HttpContext context, SocketTicketBody body, IService<IssueSocketTicketRequest, IssueSocketTicketResponse> service, CancellationToken ct) =>
            RemoteGate.Caller(context) is null
                ? ((Result<IssueSocketTicketResponse>)Core.SindriErrors.RemotePageNotFound.With("There is no such page here")).ToHttpResult()
                : (await service.Handle(new IssueSocketTicketRequest(body.Path), ct).ConfigureAwait(false)).ToHttpResult()).WithMetadata(CommandRouteMetadata.Instance);
        _ = group.MapPut("/push", SetPush).WithMetadata(CommandRouteMetadata.Instance);
        _ = group.MapDelete("/push", ClearPush).WithMetadata(CommandRouteMetadata.Instance);
        return app;
    }

    private static async Task<IResult> SetPush(HttpContext context, PushAddressBody body,
        IService<SetPushAddressRequest, PushAddressResponse> service, CancellationToken ct) =>
        RemoteGate.Caller(context) is null
            ? Refused(Core.SindriErrors.RemotePageNotFound.With("There is no such page here"))
            : Stored(await service.Handle(new SetPushAddressRequest(body.Token, body.Environment, body.Categories), ct).ConfigureAwait(false));

    private static async Task<IResult> ClearPush(HttpContext context, IService<ClearPushAddressRequest, PushAddressResponse> service, CancellationToken ct) =>
        RemoteGate.Caller(context) is null
            ? Refused(Core.SindriErrors.RemotePageNotFound.With("There is no such page here"))
            : NoContent(await service.Handle(new ClearPushAddressRequest(), ct).ConfigureAwait(false));

    private static IResult Stored(Result<PushAddressResponse> done) =>
        done.IsError ? Refused(done.Error) : ((Result<PushAnswerBody>)new PushAnswerBody(done.Value.CanSend)).ToHttpResult();

    private static IResult NoContent(Result<PushAddressResponse> done) => done.IsError ? Refused(done.Error) : TypedResults.NoContent();

    private static Task<IResult> Page(HttpContext context, IService<GetRemoteAppAssetRequest, RemoteAppAsset> service, CancellationToken ct) => Asset(context, string.Empty, service, ct);

    private static async Task<IResult> Asset(HttpContext context, string path, IService<GetRemoteAppAssetRequest, RemoteAppAsset> service, CancellationToken ct)
    {
        var asset = await service.Handle(new GetRemoteAppAssetRequest(path), ct).ConfigureAwait(false);
        if (asset.IsError)
        {
            return Refused(asset.Error);
        }

        context.Response.Headers.ContentSecurityPolicy = PageSecurityPolicy;
        return TypedResults.Bytes(asset.Value.Body, asset.Value.ContentType);
    }

    // A right code always pairs. A wrong one counts against the port's 10 a minute. Past that the code is only looked up, so a wrong one is told when to come back
    // (429) and writes nothing: the service behind this writes an audit row for each attempt it sees.
    private static async Task<IResult> Pair(HttpContext context, PairDeviceBody body, IService<PairDeviceRequest, PairDeviceResponse> service, RemotePairAttempts attempts, CancellationToken ct)
    {
        if (RemoteGate.Caller(context) is null)
        {
            return Refused(Core.SindriErrors.RemotePageNotFound.With("There is no such page here"));
        }

        var attempt = await attempts.Begin(body.Code, ct).ConfigureAwait(false);
        if (attempt.Wait is { } left)
        {
            return Capped(context, left);
        }

        var paired = await service.Handle(new PairDeviceRequest(body.Code, body.Name), ct).ConfigureAwait(false);
        if (paired.IsSuccess || !string.Equals(paired.Error.Code, Core.SindriErrors.RemotePairRefused.Code, StringComparison.Ordinal))
        {
            attempts.NotWrong(attempt);
        }

        if (paired.IsSuccess)
        {
            return TypedResults.Ok(new RemotePaired(paired.Value.DeviceId, paired.Value.Name, paired.Value.Token));
        }

        return Refused(paired.Error);
    }

    private static Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult Capped(HttpContext context, TimeSpan wait)
    {
        var seconds = Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds));
        context.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
        return Refused(Core.SindriErrors.RemotePairRateLimited.With(
            string.Create(CultureInfo.InvariantCulture, $"Too many wrong pair codes: {RemotePairLimiter.PerMinute} a minute (fix: wait {seconds} seconds, then type the code on the host's screen)")));
    }

    // why: HttpResults sits in the host's root namespace, which depends on this one, so a named method here that calls it makes a namespace cycle (ARCH-CYCLE-001)
    private static Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult Refused(Error error) =>
        TypedResults.Problem(title: error.Code, detail: error.Message, statusCode: ErrorStatus.Of(error.Kind));
}
