using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>The 'board_card_move' block: moves a board card to another column of its board through <see cref="IBoardWritePort"/>, which starts what the column starts.</summary>
/// <param name="boards">The board write port (fenced by <see cref="GraphFence.BoardWrites"/> during test runs).</param>
public sealed class BoardCardMoveBlock(IBoardWritePort boards) : IGraphBlock
{
    private static readonly BlockOutputs _outputs = new(new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["cardId"] = "string",
        ["column"] = "string",
        ["version"] = "number",
        ["changed"] = "boolean",
    });

    /// <inheritdoc />
    public string Type => "board_card_move";

    /// <inheritdoc />
    public string Title => "Move board card";

    /// <inheritdoc />
    public BlockGroup Group => BlockGroup.Outputs;

    /// <inheritdoc />
    public bool IsTrigger => false;

    /// <inheritdoc />
    public string Effect => GraphEffect.Checked;

    /// <inheritdoc />
    public BlockSchema Config { get; } = new([
        new("cardId", BlockFieldType.Text, Caption: "Card ID"),
        new("column", BlockFieldType.Text, Caption: "Column"),
    ]);

    /// <inheritdoc />
    public string Example => """{"cardId":"{{backlog.firstCardId}}","column":"Build"}""";

    /// <inheritdoc />
    public BlockOutputs OutputsFor(JsonObject config) => _outputs;

    /// <inheritdoc />
    public IReadOnlyList<(string Field, string Problem)> CheckConfig(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var problems = new List<(string Field, string Problem)>();
        var card = ConfigValues.Text(config["cardId"]);
        if (string.IsNullOrWhiteSpace(card) || (!ConfigValues.IsReference(card) && !BoardCardId.TryFrom(card.Trim(), out _)))
        {
            problems.Add(("cardId", "Use a card ID or a reference to one"));
        }

        if (string.IsNullOrWhiteSpace(ConfigValues.Text(config["column"])))
        {
            problems.Add(("column", "Name the column to move the card to"));
        }

        return problems;
    }

    /// <inheritdoc />
    public async ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!BoardCardId.TryFrom(ConfigValues.Text(context.Config["cardId"])?.Trim() ?? string.Empty, out var card))
        {
            return SindriErrors.GraphBlockFailed.With("board_card_move needs a valid 'cardId'");
        }

        if (ConfigValues.Text(context.Config["column"])?.Trim() is not { Length: > 0 } column)
        {
            return SindriErrors.GraphBlockFailed.With("board_card_move needs a non-empty 'column'");
        }

        var moved = await boards.MoveCard(new BoardCardToMove(card, column), cancellationToken).ConfigureAwait(false);
        return moved.IsError
            ? moved.Error
            : new BlockResult(new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
            {
                ["cardId"] = moved.Value.CardId.Value,
                ["column"] = moved.Value.Column,
                ["version"] = moved.Value.Version,
                ["changed"] = moved.Value.Changed,
            });
    }
}
