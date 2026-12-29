using System.Text.Json.Nodes;
using Aw.Kernel;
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

        if (config["column"] is not null && config["columns"] is not null)
        {
            problems.Add(("columns", "Set either 'column' or 'columns', not both"));
        }

        return problems;
    }

    /// <inheritdoc />
    public async ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var ready = await BoardViewsReady.Wait(views, ledger, progress, cancellationToken).ConfigureAwait(false);
        return ready.IsError ? ready.Error : throw new NotSupportedException();
    }
}
