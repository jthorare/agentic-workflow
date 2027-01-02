using Aw.Kernel.Services;
using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// The board routes (boards spec D14): GET /sindri/boards (the list and the session links), GET /sindri/boards/{board} (one board with its cards and the open-PR radar),
/// GET /sindri/boards/{board}/bindings (issue 5524: autoMove and stage workflow bindings), GET /sindri/boards/{board}/agents (issue 7014: the agents a new card can start with) and GET /sindri/board-cards/{card} (one card with its links and history, issue 5247).
/// Each binds, calls one service and maps the result.
/// A session caller's answer, and any caller's that sends fence=1, has the names, PR titles and authors inside the untrusted fence.
/// </summary>
internal static class BoardEndpoints
{
    internal static RouteGroupBuilder MapBoardReads(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/boards", static async Task<IResult> (string? fence, IService<GetBoardsRequest, GetBoardsResponse> service, ICallerContextAccessor callers, IBoardFencing fencing, CancellationToken ct) =>
        {
            var read = await service.Handle(new GetBoardsRequest(), ct).ConfigureAwait(false);
            return !read.IsError && Fenced(callers, fence) ? fencing.Boards(read.Value) : read.ToHttpResult();
        })
            .WithContract<Contracts.Boards.BoardsView>();
        _ = group.MapGet("/boards/{board}", static async Task<IResult> (string board, string? fence, int? finished, IService<GetBoardsRequest, GetBoardsResponse> service, ICallerContextAccessor callers, IBoardFencing fencing, CancellationToken ct) =>
        {
            var read = await service.Handle(new GetBoardsRequest(board, finished), ct).ConfigureAwait(false);
            return !read.IsError && Fenced(callers, fence) ? fencing.Boards(read.Value) : read.ToHttpResult();
        })
            .WithContract<Contracts.Boards.BoardsView>();
        _ = group.MapGet("/boards/{board}/bindings", static async Task<IResult> (string board, string? fence, IService<ListBoardBindingsRequest, ListBoardBindingsResponse> service, ICallerContextAccessor callers, IBoardFencing fencing, CancellationToken ct) =>
        {
            var read = await service.Handle(new ListBoardBindingsRequest(board), ct).ConfigureAwait(false);
            return !read.IsError && Fenced(callers, fence) ? fencing.Bindings(read.Value) : read.ToHttpResult();
        })
            .WithContract<Contracts.Boards.BoardBindingsListView>();
        _ = group.MapGet("/boards/{board}/skills", static async (string board, IService<ListColumnSkillsRequest, ListColumnSkillsResponse> service, CancellationToken ct) =>
            (await service.Handle(new ListColumnSkillsRequest(board), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Boards.ColumnSkillChoicesView>();

        // no fence: the answer holds agent ids, their names and Sindri's own words
        _ = group.MapGet("/boards/{board}/agents", static async (string board, IService<ListBoardAgentsRequest, ListBoardAgentsResponse> service, CancellationToken ct)
            => (await service.Handle(new ListBoardAgentsRequest(board), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Boards.BoardAgentsView>();
        _ = group.MapBoardNumbers();
        _ = group.MapBoardOutcomes();
        _ = group.MapGet("/board-cards/{card}/merge", static async (string card, IService<GetCardMergeRequest, GetCardMergeResponse> service, CancellationToken ct)
            => (await service.Handle(new GetCardMergeRequest(card), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Boards.CardMergeView>();
        _ = group.MapGet("/board-cards/{card}", static async Task<IResult> (string card, string? fence, long? beforeSeq, int? limit, IService<GetBoardCardRequest, GetBoardCardResponse> service, ICallerContextAccessor callers, IBoardFencing fencing, CancellationToken ct) =>
        {
            var read = await service.Handle(new GetBoardCardRequest(card) { BeforeSeq = beforeSeq, Limit = limit ?? 25 }, ct).ConfigureAwait(false);
            return !read.IsError && Fenced(callers, fence) ? fencing.Card(read.Value) : read.ToHttpResult();
        })
            .WithContract<Contracts.Boards.CardReplyDetailView>()
            .WithContract<Contracts.Boards.StoredCardView>();
        return group;
    }

    private static RouteGroupBuilder MapBoardOutcomes(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/boards/{board}/outcomes", static async Task<IResult> (
            string board, string? fence, IService<GetBoardOutcomesRequest, GetBoardOutcomesResponse> service,
            ICallerContextAccessor callers, IBoardFencing fencing, CancellationToken ct) =>
        {
            var read = await service.Handle(new GetBoardOutcomesRequest(board), ct).ConfigureAwait(false);
            return !read.IsError && Fenced(callers, fence) ? fencing.Outcomes(read.Value) : read.ToHttpResult();
        })
            .WithContract<Contracts.Boards.BoardOutcomesView>();
        return group;
    }

    /// <summary>POST /sindri/boards (issue 5044): makes a board. POST /sindri/boards/{board}/wall (boards spec PR 12): syncs live panes to Rex wall. POST /sindri/boards/{board}/bindings, /bindings/{binding}/state and /settings (issue 5524): stage-to-workflow bindings and auto-move settings. POST /sindri/board-cards, /board-cards/link and /board-cards/reopen (issue 5247), /board-cards/hands-off and /board-cards/move (boards spec REQ-9), /board-cards/archive (remove and restore): board and card writes for owner and agent sessions. Each binds, calls one service and fences untrusted text for session callers or fence=1.</summary>
    internal static RouteGroupBuilder MapBoardWrites(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/boards", static async Task<IResult> (CreateBoardRequest request, string? fence, IService<CreateBoardRequest, CreateBoardResponse> service, ICallerContextAccessor callers, IBoardFencing fencing, CancellationToken ct) =>
        {
            var written = await service.Handle(request, ct).ConfigureAwait(false);
            return !written.IsError && Fenced(callers, fence) ? fencing.BoardCreated(written.Value) : written.ToHttpResult();
        })
            .WithContract<Contracts.Boards.CreateBoardBody, Contracts.Boards.BoardCreatedResult>();
        _ = group.MapPost("/boards/{board}/wall", static async (string board, SyncRexWallBody? body, IService<SyncRexWallRequest, SyncRexWallResponse> service, CancellationToken ct)
            => (await service.Handle(new SyncRexWallRequest(board, body?.Rebuild ?? false), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Boards.SyncRexWallBody, Contracts.Boards.SyncRexWallResult>();
        _ = group.MapPost("/boards/{board}/wall/restore", static async (string board, IService<RestoreRexWallRequest, RestoreRexWallResponse> service, CancellationToken ct)
            => (await service.Handle(new RestoreRexWallRequest(board), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Boards.RestoreRexWallResult>();
        _ = group.MapPost("/boards/{board}/sync-linear", static async Task<IResult> (string board, string? fence, IService<SyncBoardLinearRequest, SyncBoardLinearResponse> service, ICallerContextAccessor callers, IBoardFencing fencing, CancellationToken ct) =>
        {
            var synced = await service.Handle(new SyncBoardLinearRequest(board), ct).ConfigureAwait(false);
            return !synced.IsError && Fenced(callers, fence) ? fencing.LinearSynced(synced.Value) : synced.ToHttpResult();
        })
            .WithContract<Contracts.Boards.SyncBoardLinearResult>();
        _ = group.MapPost("/boards/{board}/assignee", static async Task<IResult> (string board, string? fence, IService<SetBoardAssigneeRequest, SyncBoardLinearResponse> service, ICallerContextAccessor callers, IBoardFencing fencing, CancellationToken ct) =>
        {
            var synced = await service.Handle(new SetBoardAssigneeRequest(board), ct).ConfigureAwait(false);
            return !synced.IsError && Fenced(callers, fence) ? fencing.LinearSynced(synced.Value) : synced.ToHttpResult();
        })
            .WithContract<Contracts.Boards.SyncBoardLinearResult>();
        return MapCardWrites(group);
    }

    private static RouteGroupBuilder MapCardWrites(RouteGroupBuilder group)
    {
        _ = group.MapPost("/board-cards", static async Task<IResult> (UpsertBoardCardRequest request, string? fence, IService<UpsertBoardCardRequest, BoardCardResponse> service, ICallerContextAccessor callers, IBoardFencing fencing, CancellationToken ct) =>
        {
            var written = await service.Handle(request, ct).ConfigureAwait(false);
            return !written.IsError && Fenced(callers, fence) ? fencing.CardWritten(written.Value) : written.ToHttpResult();
        })
            .WithContract<Contracts.Boards.AddBoardCardBody, Contracts.Boards.BoardCardChangedResult>();
        _ = group.MapPost("/board-cards/finish-skill", static async (FinishColumnSkillRequest request, IService<FinishColumnSkillRequest, FinishColumnSkillResponse> service, CancellationToken ct)
            => (await service.Handle(request, ct).ConfigureAwait(false)).ToHttpResult());
        _ = group.MapPost("/board-cards/link", static async Task<IResult> (LinkBoardCardRequest request, string? fence, IService<LinkBoardCardRequest, BoardCardResponse> service, ICallerContextAccessor callers, IBoardFencing fencing, CancellationToken ct) =>
        {
            var written = await service.Handle(request, ct).ConfigureAwait(false);
            return !written.IsError && Fenced(callers, fence) ? fencing.CardWritten(written.Value) : written.ToHttpResult();
        })
            .WithContract<Contracts.Boards.LinkBoardCardBody, Contracts.Boards.BoardCardChangedResult>();
        return MapBoardBindingWrites(MapCardStateWrites(MapCardReplies(group)));
    }

    private static RouteGroupBuilder MapCardReplies(RouteGroupBuilder group)
    {
        _ = group.MapPost("/boards/cards/{card}/reply", static async (string card, ReplyToCardBody body, IService<ReplyToCardRequest, ReplyToCardResponse> service, CancellationToken ct)
            => (await service.Handle(new ReplyToCardRequest(card, body.ReplyId, body.Text, body.ExpectedVersion, body.ExpectedTarget,
                body.Accepts), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Boards.CardReplyBody, Contracts.Boards.CardReplyResult>();
        _ = group.MapPost("/boards/cards/{card}/reply/release", static async (string card, ReleaseCardReplyBody body, IService<ReleaseCardReplyRequest, ReplyToCardResponse> service, CancellationToken ct)
            => (await service.Handle(new ReleaseCardReplyRequest(card, body.ReplyId), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Boards.CardReplyReleaseBody, Contracts.Boards.CardReplyResult>();
        return group;
    }

    private static RouteGroupBuilder MapBoardBindingWrites(RouteGroupBuilder group)
    {
        _ = group.MapPost("/boards/{board}/bindings", static async Task<IResult> (string board, SaveBoardBindingBody body, string? fence, IService<SaveBoardBindingRequest, BoardBindingResponse> service, ICallerContextAccessor callers, IBoardFencing fencing, CancellationToken ct) =>
        {
            var request = new SaveBoardBindingRequest(
                board, body.Column, body.Event, body.Workflow, body.ActionName, body.Filter, body.InputMap,
                body.OutcomeDestination, body.Id, body.Skills, body.MaxAutoEntries, body.OutcomeRoutes)
            {
                Guidance = body.Guidance,
                Workflows = body.Workflows,
                MemoryNames = body.MemoryNames,
                MemoryLimit = body.MemoryLimit,
                ClearMemoryNames = body.ClearMemoryNames,
                WorkflowOrder = body.WorkflowOrder,
            };
            var written = await service.Handle(request, ct).ConfigureAwait(false);
            return !written.IsError && Fenced(callers, fence) ? fencing.BindingWritten(written.Value) : written.ToHttpResult();
        })
            .WithContract<Contracts.Boards.SaveBoardBindingBody, Contracts.Boards.BoardBindingResult>();
        _ = group.MapPost("/boards/{board}/bindings/{binding}/state", static async Task<IResult> (string board, string binding, SetBoardBindingStateBody body, string? fence, IService<SetBoardBindingStateRequest, BoardBindingResponse> service, ICallerContextAccessor callers, IBoardFencing fencing, CancellationToken ct) =>
        {
            var written = await service.Handle(new SetBoardBindingStateRequest(board, binding, body.Paused, body.Disabled), ct).ConfigureAwait(false);
            return !written.IsError && Fenced(callers, fence) ? fencing.BindingWritten(written.Value) : written.ToHttpResult();
        })
            .WithContract<Contracts.Boards.SetBoardBindingStateBody, Contracts.Boards.BoardBindingResult>();
        _ = group.MapPost("/boards/{board}/settings", static async Task<IResult> (string board, SetBoardSettingsBody body, string? fence, IService<SetBoardSettingsRequest, BoardSettingsResponse> service, ICallerContextAccessor callers, IBoardFencing fencing, CancellationToken ct) =>
        {
            var written = await service.Handle(new SetBoardSettingsRequest(board, body.AutoMove, body.MaxConcurrentAgents,
                body.AutoMergeProven, body.ClosePolicy, body.ProofRunner), ct).ConfigureAwait(false);
            return !written.IsError && Fenced(callers, fence) ? fencing.BoardSettings(written.Value) : written.ToHttpResult();
        })
            .WithContract<Contracts.Boards.SetBoardSettingsBody, Contracts.Boards.BoardSettingsResult>();
        // why no fence: only the owner gets an answer, and it holds the board's own name
        _ = group.MapPost("/boards/{board}/proof-gate", static async Task<IResult> (string board, EnableProofGateBody body,
            IService<EnableBoardProofGateRequest, EnableBoardProofGateResponse> service, CancellationToken ct) =>
            (await service.Handle(new EnableBoardProofGateRequest(board, body.AutoMergeProven, body.RequireSweeps, body.RequireLiveAppPack,
                body.ProofRunner), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Boards.Http.EnableProofGateBody, Contracts.Boards.Http.EnableBoardProofGateResponse>();
        return MapBoardArchiveWrites(group);
    }

    private static RouteGroupBuilder MapBoardArchiveWrites(RouteGroupBuilder group)
    {
        _ = group.MapPost("/boards/{board}/archive", static async Task<IResult> (string board, ArchiveBoardBody? body, string? fence, IService<ArchiveBoardRequest, ArchiveBoardResponse> service, ICallerContextAccessor callers, IBoardFencing fencing, CancellationToken ct) =>
        {
            var written = await service.Handle(new ArchiveBoardRequest(board, body?.Archived ?? true), ct).ConfigureAwait(false);
            return !written.IsError && Fenced(callers, fence) ? fencing.BoardArchived(written.Value) : written.ToHttpResult();
        })
            .WithContract<Contracts.Boards.ArchiveBoardBody, Contracts.Boards.ArchiveBoardResult>();
        _ = group.MapDelete("/boards/{board}", static async Task<IResult> (string board, string? fence, IService<ArchiveBoardRequest, ArchiveBoardResponse> service, ICallerContextAccessor callers, IBoardFencing fencing, CancellationToken ct) =>
        {
            var written = await service.Handle(new ArchiveBoardRequest(board, Archived: true), ct).ConfigureAwait(false);
            return !written.IsError && Fenced(callers, fence) ? fencing.BoardArchived(written.Value) : written.ToHttpResult();
        })
            .WithContract<Contracts.Boards.Http.ArchiveBoardResponse>();
        return group;
    }

    private static RouteGroupBuilder MapCardStateWrites(RouteGroupBuilder group)
    {
        _ = group.MapPost("/board-cards/archive", static async Task<IResult> (ArchiveBoardCardRequest request, string? fence, IService<ArchiveBoardCardRequest, BoardCardResponse> service, ICallerContextAccessor callers, IBoardFencing fencing, CancellationToken ct) =>
        {
            var written = await service.Handle(request, ct).ConfigureAwait(false);
            return !written.IsError && Fenced(callers, fence) ? fencing.CardWritten(written.Value) : written.ToHttpResult();
        })
            .WithContract<Contracts.Boards.SetBoardCardArchivedBody, Contracts.Boards.BoardCardChangedResult>();
        _ = group.MapPost("/board-cards/reopen", static async Task<IResult> (ReopenBoardCardRequest request, string? fence, IService<ReopenBoardCardRequest, BoardCardResponse> service, ICallerContextAccessor callers, IBoardFencing fencing, CancellationToken ct) =>
        {
            var written = await service.Handle(request, ct).ConfigureAwait(false);
            return !written.IsError && Fenced(callers, fence) ? fencing.CardWritten(written.Value) : written.ToHttpResult();
        })
            .WithContract<Contracts.Boards.Http.ReopenBoardCardRequest, Contracts.Boards.Http.BoardCardResponse>();
        _ = group.MapPost("/board-cards/hands-off", static async Task<IResult> (SetBoardCardHandsOffRequest request, string? fence, IService<SetBoardCardHandsOffRequest, BoardCardHandsOffResponse> service, ICallerContextAccessor callers, IBoardFencing fencing, CancellationToken ct) =>
        {
            var written = await service.Handle(request, ct).ConfigureAwait(false);
            return !written.IsError && Fenced(callers, fence) ? fencing.CardHandsOff(written.Value) : written.ToHttpResult();
        })
            .WithContract<Contracts.Boards.SetBoardCardHandsOffBody, Contracts.Boards.BoardCardChangedResult>();
        _ = group.MapPost("/board-cards/move", static async Task<IResult> (MoveBoardCardRequest request, string? fence, IService<MoveBoardCardRequest, BoardCardResponse> service, ICallerContextAccessor callers, IBoardFencing fencing, CancellationToken ct) =>
        {
            var written = await service.Handle(request, ct).ConfigureAwait(false);
            return !written.IsError && Fenced(callers, fence) ? fencing.CardWritten(written.Value) : written.ToHttpResult();
        })
            .WithContract<Contracts.Boards.MoveBoardCardBody, Contracts.Boards.BoardCardChangedResult>();
        return MapCardDetailsWrite(group);
    }

    private static RouteGroupBuilder MapCardDetailsWrite(RouteGroupBuilder group)
    {
        _ = group.MapPost("/board-cards/details", static async Task<IResult> (SetBoardCardDetailsRequest request, string? fence, IService<SetBoardCardDetailsRequest, BoardCardResponse> service, ICallerContextAccessor callers, IBoardFencing fencing, CancellationToken ct) =>
        {
            var written = await service.Handle(request, ct).ConfigureAwait(false);
            return !written.IsError && Fenced(callers, fence) ? fencing.CardWritten(written.Value) : written.ToHttpResult();
        })
            .WithContract<Contracts.Boards.SetBoardCardDetailsBody, Contracts.Boards.BoardCardChangedResult>();
        return group;
    }

    internal sealed record ReplyToCardBody(string ReplyId, string Text, long ExpectedVersion, string ExpectedTarget, IReadOnlyList<string>? Accepts = null);

    internal sealed record ReleaseCardReplyBody(string ReplyId);

    internal sealed record SyncRexWallBody(bool Rebuild = false);

    internal sealed record SaveBoardBindingBody(
        string Column,
        string Event,
        string? Workflow = null,
        string? ActionName = null,
        BoardBindingFilter? Filter = null,
        IReadOnlyDictionary<string, string>? InputMap = null,
        string? OutcomeDestination = null,
        string? Id = null,
        IReadOnlyList<BoardColumnSkill>? Skills = null,
        int? MaxAutoEntries = null,
        IReadOnlyDictionary<string, string>? OutcomeRoutes = null,
        string? Guidance = null,
        IReadOnlyList<string>? Workflows = null,
        IReadOnlyList<string>? MemoryNames = null,
        int? MemoryLimit = null,
        bool ClearMemoryNames = false,
        EnterWorkflowOrder? WorkflowOrder = null);

    internal sealed record SetBoardBindingStateBody(bool Paused = false, bool Disabled = false);

    internal sealed record SetBoardSettingsBody(bool? AutoMove = null, int? MaxConcurrentAgents = null,
        bool? AutoMergeProven = null, BoardClosePolicy? ClosePolicy = null, ProofRunnerConfig? ProofRunner = null);

    internal sealed record EnableProofGateBody(
        bool AutoMergeProven = false, bool RequireSweeps = false, bool RequireLiveAppPack = false, ProofRunnerConfig? ProofRunner = null);

    internal sealed record ArchiveBoardBody(bool Archived = true);

    // Called from the route lambdas, with ToHttpResult, so Endpoints never names the host namespace's HttpResults from a method of its own (ARCH-CYCLE-001).
    internal static bool Fenced(ICallerContextAccessor callers, string? fence) => callers.Current?.Class == CallerClass.Session || TodoWire.Piped(fence);
}
