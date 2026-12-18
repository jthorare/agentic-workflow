using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// The 'board_settle' block (boards spec REQ-9, REQ-10): once a card's PR merged, removes the card's worktrees (never forced) and moves the card to its board's last column, through
/// <see cref="IBoardSettlePort"/>. The port refuses a run that may not do it; the config can't grant it anything.
/// </summary>
/// <param name="boards">Settles the card.</param>
public sealed class BoardSettleBlock(IBoardSettlePort boards) : IGraphBlock
{
    /// <summary>The block's type name.</summary>
    public const string TypeName = "board_settle";

    private static readonly BlockOutputs _outputs = new(new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["cardId"] = "string",
        ["column"] = "string",
        ["removedWorktrees"] = "array",
        ["changed"] = "boolean",
    });

    /// <inheritdoc />
    public string Type => TypeName;

    /// <inheritdoc />
    public string Title => "Settle board card";

    /// <inheritdoc />
    public BlockGroup Group => BlockGroup.Outputs;

    /// <inheritdoc />
    public bool IsTrigger => false;

    /// <inheritdoc />
    public BlockSchema Config { get; } = new([new("cardId", BlockFieldType.Text, Caption: "Card ID")]);

    /// <inheritdoc />
    public string Example => """{"cardId":"{{trigger.payload.cardId}}"}""";

    /// <inheritdoc />
    public BlockOutputs OutputsFor(JsonObject config) => _outputs;

    /// <inheritdoc />
    public IReadOnlyList<(string Field, string Problem)> CheckConfig(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return config["cardId"] is JsonValue value && value.TryGetValue<string>(out var text) && (ConfigValues.IsReference(text) || BoardCardId.TryFrom(text, out _))
            ? []
            : [("cardId", "Use a board card ID or a reference to one")];
    }

    /// <inheritdoc />
    public async ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Config["cardId"] is not JsonValue value || !value.TryGetValue<string>(out var text) || !BoardCardId.TryFrom(text, out var card))
        {
            return SindriErrors.GraphBlockFailed.With("board_settle needs a valid cardId");
        }

        var settled = await boards.Settle(context.RunId, card, cancellationToken).ConfigureAwait(false);
        if (settled.IsError)
        {
            return settled.Error;
        }

        return new BlockResult(new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
        {
            ["cardId"] = settled.Value.Card.Value,
            ["column"] = settled.Value.Column,
            ["removedWorktrees"] = new JsonArray([.. settled.Value.Removed.Select(static id => (JsonNode?)JsonValue.Create(id))]),
            ["changed"] = settled.Value.Changed,
        });
    }
}
