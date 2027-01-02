using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>The 'board_list_cards' block: counts and lists the cards on a board, all of them or those in the named columns, the longest unchanged first.</summary>
/// <param name="views">The board and card projections.</param>
/// <param name="ledger">The durable head, including changes the projector has not seen.</param>
/// <param name="progress">Waits for the projector to reach that head.</param>
public sealed class BoardListCardsBlock(IViewReader views, ILedgerReader ledger, IProjectorStatus progress) : IGraphBlock
{
    // why: a step's output is cut at 64 KB and a later step can't read a cut one, so a long column lists fewer cards; 'count' stays the full number
    private const int MaxCardsLength = 48 * 1024;

    private static readonly BlockOutputs _outputs = new(new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["count"] = "number",
        ["cards"] = "array",
        ["firstCardId"] = "string?",
    });

    /// <inheritdoc />
    public string Type => "board_list_cards";

    /// <inheritdoc />
    public string Title => "List board cards";

    /// <inheritdoc />
    public BlockGroup Group => BlockGroup.Data;

    /// <inheritdoc />
    public bool IsTrigger => false;

    /// <inheritdoc />
    public string Effect => GraphEffect.Read;

    /// <inheritdoc />
    public BlockSchema Config { get; } = new([
        new("board", BlockFieldType.Text, Caption: "Board ID"),
        new("column", BlockFieldType.Text, Required: false, Caption: "Column"),
        new("columns", BlockFieldType.TextList, Required: false, Caption: "Columns"),
    ]);

    /// <inheritdoc />
    public string Example => """{"board":"{{trigger.payload.boardId}}","column":"Backlog"}""";

    /// <inheritdoc />
    public BlockOutputs OutputsFor(JsonObject config) => _outputs;

    /// <inheritdoc />
    public IReadOnlyList<(string Field, string Problem)> CheckConfig(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var problems = new List<(string Field, string Problem)>();
        var board = ConfigValues.Text(config["board"]);
        if (string.IsNullOrWhiteSpace(board) || (!ConfigValues.IsReference(board) && !BoardId.TryFrom(board.Trim(), out _)))
        {
            problems.Add(("board", "Use a board ID or a reference to one"));
        }

        if (config.ContainsKey("column") && config.ContainsKey("columns"))
        {
            problems.Add(("columns", "Set either 'column' or 'columns', not both"));
        }

        return problems;
    }

    /// <inheritdoc />
    public async ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!BoardId.TryFrom(ConfigValues.Text(context.Config["board"])?.Trim() ?? string.Empty, out var board))
        {
            return SindriErrors.GraphBlockFailed.With("board_list_cards needs a valid 'board' ID");
        }

        if (Wanted(context.Config) is not { } wanted)
        {
            return SindriErrors.GraphBlockFailed.With("board_list_cards needs 'column' as one name or 'columns' as a list of names; leave both out for every card");
        }

        var ready = await BoardViewsReady.Wait(views, ledger, progress, cancellationToken).ConfigureAwait(false);
        return ready.IsError ? ready.Error : await Read(board, wanted, cancellationToken).ConfigureAwait(false);
    }

    // the column names asked for, empty for every column; null when the config names none it can read
    private static List<string>? Wanted(JsonObject config)
    {
        // why: a reference that gave nothing is not "every column"
        if (!config.ContainsKey("column") && !config.ContainsKey("columns"))
        {
            return [];
        }

        JsonNode?[] named = config["columns"] is { } columns ? [.. columns as JsonArray ?? []] : [config["column"]];
        var names = named.Select(Name).ToList();
        return names.Count == 0 || names.Contains(string.Empty, StringComparer.Ordinal) ? null : names;
    }

    private static string Name(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var name) ? name.Trim() : string.Empty;

    private async ValueTask<Result<BlockResult>> Read(BoardId id, List<string> wanted, CancellationToken cancellationToken)
    {
        var found = await views.Get<BoardRow>(ViewNames.Boards, id.Value, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        if (found.Value is not { Archived: false } board)
        {
            return SindriErrors.BoardNotFound.With($"No board {id.Value}");
        }

        // why: a misspelt column would count 0 for ever, and a schedule that fills up to a number would then start a card at every tick
        if (wanted.FirstOrDefault(w => !board.Columns.Contains(w, StringComparer.OrdinalIgnoreCase)) is { } unknown)
        {
            return SindriErrors.GraphBlockFailed.With($"the board {id.Value} has no column '{unknown}' (its columns: {string.Join(", ", board.Columns)})");
        }

        var rows = await views.Where<BoardCardRow>(ViewNames.BoardCards, ViewColumn.Board, id.Value, cancellationToken).ConfigureAwait(false);
        return rows.IsError
            ? rows.Error
            : Listed([.. rows.Value
                .Where(c => !c.Archived && !c.Removed && board.Shows(c.Id) && (wanted.Count == 0 || wanted.Contains(c.Column, StringComparer.OrdinalIgnoreCase)))
                .OrderBy(static c => c.UpdatedAt).ThenBy(static c => c.Id.Value, StringComparer.Ordinal)]);
    }

    private static BlockResult Listed(IReadOnlyList<BoardCardRow> cards) => new(new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
    {
        ["count"] = cards.Count,
        ["cards"] = Json(cards),
        ["firstCardId"] = cards.FirstOrDefault(static c => !c.HandsOff)?.Id.Value,   // why: a move of a hands-off card is refused, so one at the front would stop a schedule for good
    });

    private static JsonArray Json(IReadOnlyList<BoardCardRow> cards)
    {
        var listed = new JsonArray();
        var length = 0;
        foreach (var card in cards)
        {
            var item = new JsonObject
            {
                ["id"] = card.Id.Value,
                ["title"] = card.Title,
                ["column"] = card.Column,
                ["issueKey"] = card.IssueKey,
                ["primaryPr"] = card.PrimaryPr,
            };
            length += item.ToJsonString().Length;
            if (length > MaxCardsLength)
            {
                break;
            }

            listed.Add((JsonNode)item);
        }

        return listed;
    }
}
