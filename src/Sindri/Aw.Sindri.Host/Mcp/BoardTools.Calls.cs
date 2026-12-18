using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Services;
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
        Create => CallCreate(services, arguments, ct),
        CardGet => CallCardGet(services, arguments, ct),
        CardUpsert => CallCardUpsert(services, arguments, ct),
        CardLink => CallCardLink(services, arguments, ct),
        CardMove => CallCardMove(services, arguments, ct),
        CardReopen => CallCardReopen(services, arguments, ct),
        CardHandsOff => CallCardHandsOff(services, arguments, ct),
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
        if ((Failed(page) ?? Failed(board)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var read = await services.GetRequiredService<IService<GetBoardsRequest, GetBoardsResponse>>().Handle(new GetBoardsRequest(board.Value), ct).ConfigureAwait(false);
        return McpResults.From(services, read, static r => r.Board is { } b ? string.Create(CultureInfo.InvariantCulture, $"board {b.Board.Id.Value}: {b.Cards.Count} card(s), {b.PrOnly.Count} radar PR(s)") : "board read", FencePlan.Boards, page.Value);
    }

    private static async ValueTask<CallToolResult> CallCreate(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(Create, arguments, "name", "repo");
        var name = McpArguments.RequiredString(Create, arguments, "name", "Release board");
        var repo = McpArguments.OptionalString(Create, arguments, "repo");
        if ((refused ?? Failed(name) ?? Failed(repo)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var made = await services.GetRequiredService<IService<CreateBoardRequest, CreateBoardResponse>>().Handle(new CreateBoardRequest(name.Value, repo.Value), ct).ConfigureAwait(false);
        if (made.IsSuccess)
        {
            await CatchUp(services, made.Value.Accepted.Sequence, ct).ConfigureAwait(false);
        }

        return McpResults.From(services, made, static r => string.Create(CultureInfo.InvariantCulture, $"created board {r.Board.Id.Value} (seq {r.Accepted.Sequence})"), FencePlan.BoardCreated);
    }

    private static async ValueTask<CallToolResult> CallCardGet(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        if (McpArguments.Only(CardGet, arguments, ["card", .. McpArguments.PageNames]) is { } refused)
        {
            return McpResults.Failure(services, refused);
        }

        var page = McpArguments.ReadPage(arguments);
        var card = McpArguments.RequiredString(CardGet, arguments, "card", "crd_0123456789abcdef");
        if ((Failed(page) ?? Failed(card)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var read = await services.GetRequiredService<IService<GetBoardCardRequest, GetBoardCardResponse>>().Handle(new GetBoardCardRequest(card.Value), ct).ConfigureAwait(false);
        return McpResults.From(services, read, static r => string.Create(CultureInfo.InvariantCulture, $"card {r.Card.Id.Value} ({r.Card.Column}, v{r.Card.Version}, {r.Links.Count} link(s))"), FencePlan.BoardCard, page.Value);
    }

    private static async ValueTask CatchUp(IServiceProvider services, long sequence, CancellationToken ct)
    {
        if (sequence > 0)
        {
            _ = await services.GetRequiredService<IProjectorStatus>().WaitFor(sequence, SindriTools.WaitForViews, ct).ConfigureAwait(false);
        }
    }

    private static Error? Failed<T>(Result<T> result) => result.IsError ? result.Error : null;

    private static Error? FirstError(params Error?[] errors) => errors.FirstOrDefault(static e => e is not null);
}
