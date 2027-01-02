using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Features.Mate;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// The Centralized Mate's routes (Boards PR 8): GET /sindri/mate says whether its session runs (the session name, the forwarder's port, the tmux socket and the attach command), and POST /sindri/mate/restart[?fresh=true] starts it or replaces the one that runs, on its last conversation unless 'fresh' asks for a new one.
/// POST /sindri/mate/switch lets another agent or model go on as the Mate (issue 5696); its service refuses everyone but the owner.
/// GET and POST /sindri/mate/messages are the owner's chat with it (issue 5668): both services refuse every agent session.
/// The Mate's own MCP route (/sindri/mate/mcp) is not here: only the forwarder, with the launch secret, reaches it.
/// </summary>
internal static class MateEndpoints
{
    internal const string Messages = "/sindri/mate/messages";

    private const double MaxWaitSeconds = 30 * 24 * 60 * 60;

    internal static RouteGroupBuilder MapMateRead(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/mate", static async (IService<GetMateRequest, MateStatus> service, CancellationToken ct) =>
            (await service.Handle(new GetMateRequest(), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Boards.MateStatusView>();
        _ = group.MapGet("/mate/messages", static async (IService<GetMateMessagesRequest, GetMateMessagesResponse> service, HttpContext context, long? after, string? conversation, long? before, CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            return (await service.Handle(new GetMateMessagesRequest(after, conversation, before), ct).ConfigureAwait(false)).ToHttpResult();
        })
            .WithContract<Contracts.Boards.MateMessagesView>();
        // one long wait (issue 5730): the client's disconnect and the control plane's stop both end it, and ending it acknowledges nothing
        _ = group.MapGet("/mate/events", static async (IService<WatchMateRequest, MateBatch> service, IHostApplicationLifetime lifetime, HttpContext context,
                long? after, [Microsoft.AspNetCore.Mvc.FromQuery(Name = "for")] double? seconds) =>
        {
            if (seconds is <= 0 or > MaxWaitSeconds)
            {
                return ((Result<MateBatch>)SindriErrors.InvalidInput.With("'for' is a number of seconds above 0")).ToHttpResult();
            }

            context.Response.Headers.CacheControl = "no-store";
            using var either = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, lifetime.ApplicationStopping);
            try
            {
                var request = new WatchMateRequest(after, seconds is { } wait ? TimeSpan.FromSeconds(wait) : null);
                return (await service.Handle(request, either.Token).ConfigureAwait(false)).ToHttpResult();
            }
            catch (OperationCanceledException) when (lifetime.ApplicationStopping.IsCancellationRequested)
            {
                return ((Result<MateBatch>)SindriErrors.NotRunning.With("Sindri is stopping; watch again when it is back")).ToHttpResult();
            }
        })
            .WithContract<Contracts.Boards.Http.MateBatch>();
        return MapMateAsksRead(group);
    }

    private static RouteGroupBuilder MapMateAsksRead(RouteGroupBuilder group)
    {
        _ = group.MapGet("/mate/asks", static async Task<IResult> (
            string? fence,
            IService<ListMateAsksRequest, MateAskView[]> service,
            ICallerContextAccessor callers,
            IBoardFencing fencing,
            CancellationToken ct) =>
        {
            var listed = await service.Handle(new ListMateAsksRequest(), ct).ConfigureAwait(false);
            var isFenced = BoardEndpoints.Fenced(callers, fence) || callers.Current?.IsMate == true;
            return !listed.IsError && isFenced ? fencing.MateAsks(listed.Value) : listed.ToHttpResult();
        }).WithContract<Contracts.Boards.MateAskView[]>();
        _ = group.MapGet("/mate/asks/{id}", static async Task<IResult> (string id, string? fence, IService<GetMateAskRequest, MateAskView> service, ICallerContextAccessor callers, IBoardFencing fencing, CancellationToken ct) =>
        {
            var read = await service.Handle(new GetMateAskRequest(id), ct).ConfigureAwait(false);
            return !read.IsError && (BoardEndpoints.Fenced(callers, fence) || callers.Current?.IsMate == true) ? fencing.MateAsk(read.Value) : read.ToHttpResult();
        })
            .WithContract<Contracts.Boards.MateAskView>();
        return group;
    }

    internal static RouteGroupBuilder MapMateWrites(this RouteGroupBuilder group)
    {
        // 'fresh=true' begins a new conversation; without it the Mate resumes its last one when it can (issue 5966)
        _ = group.MapPost("/mate/restart", static async (bool? onlyIfStopped, bool? fresh, IService<RestartMateRequest, MateStatus> service, CancellationToken ct) =>
            (await service.Handle(new RestartMateRequest(OnlyIfStopped: onlyIfStopped ?? false, Fresh: fresh ?? false),
                ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Boards.MateStatusView>();
        // another agent or model goes on as the Mate, at the end of the running answer (issue 5696)
        _ = group.MapPost("/mate/switch", static async (SwitchMateRequest body, IService<SwitchMateRequest, MateStatus> service, CancellationToken ct) =>
            (await service.Handle(body, ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Boards.SwitchMateBody, Contracts.Boards.MateStatusView>();
        _ = group.MapPost("/mate/messages", static async (MessageMateBody body, IService<MessageMateRequest, MessageMateResponse> service, CancellationToken ct) =>
            (await service.Handle(new MessageMateRequest(body.Id, body.Text, body.Conversation), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Boards.MateMessageBody, Contracts.Boards.MateMessageResult>();
        _ = group.MapPost("/mate/asks", static async Task<IResult> (AskMateBody body, string? fence, IService<AskMateRequest, MateAskView> service, ICallerContextAccessor callers, IBoardFencing fencing, CancellationToken ct) =>
        {
            var asked = await service.Handle(new AskMateRequest(body.Id, body.Card, body.Question, body.TimeoutSeconds), ct).ConfigureAwait(false);
            return !asked.IsError && BoardEndpoints.Fenced(callers, fence) ? fencing.MateAsk(asked.Value) : asked.ToHttpResult();
        })
            .WithContract<Contracts.Boards.Http.AskMateBody, Contracts.Boards.Http.MateAskView>();
        _ = group.MapPost("/mate/asks/{id}/answer", static async Task<IResult> (string id, AnswerMateAskBody body, string? fence, IService<AnswerMateAskRequest, MateAskView> service, ICallerContextAccessor callers, IBoardFencing fencing, CancellationToken ct) =>
        {
            var answered = await service.Handle(new AnswerMateAskRequest(id, body.Answer), ct).ConfigureAwait(false);
            return !answered.IsError && (BoardEndpoints.Fenced(callers, fence) || callers.Current?.IsMate == true) ? fencing.MateAsk(answered.Value) : answered.ToHttpResult();
        })
            .WithContract<Contracts.Boards.AnswerMateAskBody, Contracts.Boards.MateAskView>();
        return group;
    }

    internal sealed record MessageMateBody(string Id, string Text, string Conversation);

    internal sealed record AskMateBody(string Id, string Card, string Question, int? TimeoutSeconds = null);

    internal sealed record AnswerMateAskBody(string Answer);
}
