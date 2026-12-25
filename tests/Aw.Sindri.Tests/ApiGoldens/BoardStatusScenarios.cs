using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>The golden of 'GET /sindri/boards/{board}': each stored card carries its status (seam A).</summary>
internal static class BoardStatusScenarios
{
    internal const string Slug = "boards-id";
    internal const string Composed = "composed";

    private static readonly BoardId _board = BoardId.From("brd-golden");

    public static async Task<string> Answer(GoldenHost host, CancellationToken ct)
    {
        await ViewScenarios.Append(host, EventTypes.BoardCreated, new BoardCreated(_board, "Golden", ["To Do", "Done", "Shipped"], Repo: null), "board.created:" + _board.Value, ct);
        await Card(host, "crd-idle", "To Do", "Nothing runs here", ct);
        await Card(host, "crd-done", "Done", "Finished", ct);
        await Card(host, "crd-shipped", "Shipped", "Out", ct);
        await ViewScenarios.CatchUp(host, ct);
        return (await host.Http.Ask(Get($"/sindri/boards/{_board.Value}", ItemScenarios.Human(host)))).Body;
    }

    private static Task Card(GoldenHost host, string id, string column, string title, CancellationToken ct) =>
        ViewScenarios.Append(host, EventTypes.BoardCardAdded, new BoardCardAdded(BoardCardId.From(id), _board, column, title, IssueKey: null, PrimaryPr: null), "board.card.added:" + id, ct);
}
