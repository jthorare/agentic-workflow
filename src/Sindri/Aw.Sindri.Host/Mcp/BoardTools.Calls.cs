using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

internal static partial class BoardTools
{
    /// <summary>Dispatches one board_* tool call.</summary>
    internal static ValueTask<CallToolResult> Call(string name, IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct) => name switch
    {
        List => CallList(services, arguments, ct),
        Get => CallGet(services, arguments, ct),
        PrRadar => CallPrRadar(services, arguments, ct),
        Outcomes => CallOutcomes(services, arguments, ct),
        Create => CallCreate(services, arguments, ct),
        SyncLinear => CallSyncLinear(services, arguments, ct),
        CardGet => CallCardGet(services, arguments, ct),
        CardUpsert => CallCardUpsert(services, arguments, ct),
        CardDetails => CallCardDetails(services, arguments, ct),
        RepoList => CallRepoList(services, arguments, ct),
        LinearTeamList => CallLinearTeamList(services, arguments, ct),
        CardLink => CallCardLink(services, arguments, ct),
        CardFinish => CallCardFinish(services, arguments, ct),
        CardMove => CallCardMove(services, arguments, ct),
        CardReply => CallCardReply(services, arguments, ct),
        AgentWake => CallAgentWake(services, arguments, ct),
        AgentGet => CallAgentGet(services, arguments, ct),
        CardReopen => CallCardReopen(services, arguments, ct),
        CardRemove => CallCardRemove(services, arguments, ct),
        CardHandsOff => CallCardHandsOff(services, arguments, ct),
        BindingsList => CallBindingsList(services, arguments, ct),
        BindingSave => CallBindingSave(services, arguments, ct),
        BindingSetState => CallBindingSetState(services, arguments, ct),
        SettingsUpdate => CallSettingsUpdate(services, arguments, ct),
        Archive => CallArchive(services, arguments, ct),
        _ => throw new UnreachableException($"BoardTools has no handler for '{name}'"),
    };

    private static async ValueTask<CallToolResult> CallList(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        if (McpArguments.Only(List, arguments, McpArguments.PageNames) is { } refused)
        {
            return McpResults.Failure(services, refused);
        }

        var page = McpArguments.ReadPage(arguments);
        if (page.IsError)
        {
            return McpResults.Failure(services, page.Error);
        }

        var read = await services.GetRequiredService<IService<GetBoardsRequest, GetBoardsResponse>>().Handle(new GetBoardsRequest(), ct).ConfigureAwait(false);
        return McpResults.From(services, read, static r => string.Create(CultureInfo.InvariantCulture, $"{r.Boards.Count} board(s)"), FencePlan.Boards, page.Value);
    }

    private static async ValueTask<CallToolResult> CallGet(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        if (McpArguments.Only(Get, arguments, ["board", .. McpArguments.PageNames]) is { } refused)
        {
            return McpResults.Failure(services, refused);
        }

        var page = McpArguments.ReadPage(arguments);
        var board = McpArguments.RequiredString(Get, arguments, "board", "brd_0123456789abcdef");
        if ((McpArguments.Failed(page) ?? McpArguments.Failed(board)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var read = await services.GetRequiredService<IService<GetBoardsRequest, GetBoardsResponse>>().Handle(new GetBoardsRequest(board.Value), ct).ConfigureAwait(false);
        return McpResults.From(services, read, static r => r.Board is { } b ? string.Create(CultureInfo.InvariantCulture, $"board {b.Board.Id.Value}: {b.Cards.Count} card(s), {b.PrOnly.Count} radar PR(s)") : "board read", FencePlan.Boards, page.Value);
    }

    private static async ValueTask<CallToolResult> CallPrRadar(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        if (McpArguments.Only(PrRadar, arguments, ["board", .. McpArguments.PageNames]) is { } refused)
        {
            return McpResults.Failure(services, refused);
        }

        var page = McpArguments.ReadPage(arguments);
        var board = McpArguments.OptionalString(PrRadar, arguments, "board");
        if ((McpArguments.Failed(page) ?? McpArguments.Failed(board)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var read = await services.GetRequiredService<IService<GetBoardPrRadarRequest, GetBoardPrRadarResponse>>().Handle(new GetBoardPrRadarRequest(board.Value), ct).ConfigureAwait(false);
        return McpResults.From(services, read, static r => string.Create(CultureInfo.InvariantCulture, $"{r.Prs.Count} open PR(s) left behind"), FencePlan.BoardPrRadar, page.Value);
    }

    private static async ValueTask<CallToolResult> CallOutcomes(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        if (McpArguments.Only(Outcomes, arguments, ["board", .. McpArguments.PageNames]) is { } refused)
        {
            return McpResults.Failure(services, refused);
        }

        var page = McpArguments.ReadPage(arguments);
        var board = McpArguments.RequiredString(Outcomes, arguments, "board", "brd_0123456789abcdef");
        if ((McpArguments.Failed(page) ?? McpArguments.Failed(board)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var read = await services.GetRequiredService<IService<GetBoardOutcomesRequest, GetBoardOutcomesResponse>>()
            .Handle(new GetBoardOutcomesRequest(board.Value), ct).ConfigureAwait(false);
        return McpResults.From(services, read,
            static r => string.Create(CultureInfo.InvariantCulture,
                $"{r.ProvenCount} proven, {r.UnprovenCount} unproven, {r.StaleCount} stale, {r.SubjectivePendingCount} waiting for a look"),
            FencePlan.BoardOutcomes, page.Value);
    }

    private static async ValueTask<CallToolResult> CallCreate(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(Create, arguments, "name", "repo", "projectKey", "assignedToMe", "columns");
        var name = McpArguments.RequiredString(Create, arguments, "name", "Release board");
        var repo = McpArguments.OptionalString(Create, arguments, "repo");
        var projectKey = McpArguments.OptionalString(Create, arguments, "projectKey");
        var mine = McpArguments.OptionalBool(Create, arguments, "assignedToMe");
        var columns = McpArguments.OptionalStringArray(Create, arguments, "columns");
        if (McpArguments.FirstError(refused, McpArguments.Failed(name), McpArguments.Failed(repo), McpArguments.Failed(projectKey), McpArguments.Failed(mine), McpArguments.Failed(columns)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var made = await services.GetRequiredService<IService<CreateBoardRequest, CreateBoardResponse>>().Handle(new CreateBoardRequest(name.Value, repo.Value, projectKey.Value, mine.Value ?? false, columns.Value), ct).ConfigureAwait(false);
        if (made.IsSuccess)
        {
            _ = await CatchUp(services, made.Value.Accepted.Sequence, ct).ConfigureAwait(false);
        }

        return McpResults.From(services, made, static r => string.Create(CultureInfo.InvariantCulture, $"created board {r.Board.Id.Value} (seq {r.Accepted.Sequence})"), FencePlan.BoardCreated);
    }

    private static async ValueTask<CallToolResult> CallSyncLinear(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(SyncLinear, arguments, "board");
        var board = McpArguments.RequiredString(SyncLinear, arguments, "board", "brd_0123456789abcdef");
        if ((refused ?? McpArguments.Failed(board)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var synced = await services.GetRequiredService<IService<SyncBoardLinearRequest, SyncBoardLinearResponse>>().Handle(new SyncBoardLinearRequest(board.Value), ct).ConfigureAwait(false);
        if (synced.IsSuccess && synced.Value.Sequence is { } seq)
        {
            _ = await CatchUp(services, seq, ct).ConfigureAwait(false);
        }

        return McpResults.From(
            services,
            synced,
            static r => string.Create(CultureInfo.InvariantCulture, $"synced board {r.BoardId.Value}: +{r.Added} added, ~{r.Updated} updated, {r.Skipped} skipped ({r.Total} total)"),
            FencePlan.BoardLinearSynced);
    }

    private static async ValueTask<CallToolResult> CallCardGet(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        if (McpArguments.Only(CardGet, arguments, ["card", .. McpArguments.PageNames]) is { } refused)
        {
            return McpResults.Failure(services, refused);
        }

        var page = McpArguments.ReadPage(arguments);
        var card = McpArguments.RequiredString(CardGet, arguments, "card", "crd_0123456789abcdef");
        if ((McpArguments.Failed(page) ?? McpArguments.Failed(card)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var read = await services.GetRequiredService<IService<GetBoardCardRequest, GetBoardCardResponse>>().Handle(new GetBoardCardRequest(card.Value), ct).ConfigureAwait(false);
        return McpResults.From(services, read, static r => string.Create(CultureInfo.InvariantCulture, $"card {r.Card.Id.Value} ({r.Card.Column}, v{r.Card.Version}, {r.Links.Count} link(s))"), FencePlan.BoardCard, page.Value);
    }

    private static async ValueTask<CallToolResult> CallCardReply(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(CardReply, arguments, "card", "text", "replyId");
        var card = McpArguments.RequiredString(CardReply, arguments, "card", "crd_0123456789abcdef");
        var text = McpArguments.RequiredString(CardReply, arguments, "text", "Run the tests again");
        var replyId = McpArguments.OptionalString(CardReply, arguments, "replyId");
        if ((refused ?? McpArguments.Failed(card) ?? McpArguments.Failed(text) ?? McpArguments.Failed(replyId)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var read = await services.GetRequiredService<IService<GetBoardCardRequest, GetBoardCardResponse>>().Handle(new GetBoardCardRequest(card.Value), ct).ConfigureAwait(false);
        if (read.IsError)
        {
            return McpResults.Failure(services, read.Error);
        }

        var sent = await services.GetRequiredService<IService<ReplyToCardRequest, ReplyToCardResponse>>()
            .Handle(new ReplyToCardRequest(card.Value, replyId.Value ?? Guid.NewGuid().ToString("D"), text.Value, read.Value.Card.Version, read.Value.Reply?.Target ?? "none"), ct).ConfigureAwait(false);
        return McpResults.From(services, sent, static r => $"reply {r.ReplyId.Value}: {r.Outcome}{(r.To is { } to ? " to " + to : string.Empty)}", FencePlan.BoardCard);
    }

    private static async ValueTask<Error?> CatchUp(IServiceProvider services, long sequence, CancellationToken ct)
    {
        if (sequence <= 0)
        {
            return null;
        }

        var waited = await services.GetRequiredService<IProjectorStatus>().WaitFor(sequence, SindriTools.WaitForViews, ct).ConfigureAwait(false);
        return waited.IsError ? waited.Error : null;
    }
}
