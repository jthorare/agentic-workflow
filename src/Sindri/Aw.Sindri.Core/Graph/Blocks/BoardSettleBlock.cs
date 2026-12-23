using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Boards;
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
        ["keptWorktrees"] = "array",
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
        return config["cardId"] is JsonValue value && value.TryGetValue<string>(out var text)
            && (ConfigValues.IsReference(text) || BoardCardId.TryFrom(text, out _) || BoardPr.TryParse(text, out _, out _))
            ? []
            : [("cardId", "Use a board card ID, a PR (owner/repo#N), or a reference to one")];
    }

    /// <inheritdoc />
    public async ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Config["cardId"] is not JsonValue value || !value.TryGetValue<string>(out var raw))
        {
            return SindriErrors.GraphBlockFailed.With("board_settle needs a valid cardId");
        }

        var text = raw.Trim();
        if (BoardCardId.TryFrom(text, out var card))
        {
            var settled = await boards.Settle(context.RunId, card, cancellationToken).ConfigureAwait(false);
            return settled.IsError ? settled.Error : ToResult(settled.Value);
        }

        if (BoardPr.TryParse(text, out var repo, out var number))
        {
            var settled = await boards.SettleByPr(context.RunId, BoardPr.Format(repo, number), cancellationToken).ConfigureAwait(false);
            return settled.IsError ? settled.Error : ToResult(settled.Value);
        }

        return SindriErrors.GraphBlockFailed.With("board_settle needs a valid cardId or PR (owner/repo#N)");
    }

    private static BlockResult ToResult(BoardSettled? settled) => settled is null
        ? new BlockResult(new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
        {
            ["cardId"] = string.Empty,
            ["column"] = string.Empty,
            ["removedWorktrees"] = new JsonArray(),
            ["keptWorktrees"] = new JsonArray(),
            ["changed"] = false,
        })
        : new BlockResult(new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
        {
            ["cardId"] = settled.Card.Value,
            ["column"] = settled.Column,
            ["removedWorktrees"] = Texts(settled.Removed),
            ["keptWorktrees"] = Texts(settled.Kept),
            ["changed"] = settled.Changed,
        });

    private static JsonArray Texts(IReadOnlyList<string> texts) => new([.. texts.Select(static text => (JsonNode?)JsonValue.Create(text))]);
}
