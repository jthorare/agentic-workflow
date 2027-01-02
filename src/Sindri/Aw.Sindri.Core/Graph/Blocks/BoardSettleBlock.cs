using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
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
        [BoardSettled.RemovedField] = "array",
        ["keptWorktrees"] = "array",
        ["changed"] = "boolean",
        ["note"] = "string",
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
            return Answer(context, settled.IsError ? settled.Error : Results.Success<BoardSettled?>(settled.Value));
        }

        if (BoardPr.TryParse(text, out var repo, out var number))
        {
            return Answer(context, await boards.SettleByPr(context.RunId, BoardPr.Format(repo, number), cancellationToken).ConfigureAwait(false));
        }

        return SindriErrors.GraphBlockFailed.With("board_settle needs a valid cardId or PR (owner/repo#N)");
    }

    // why: a settle that stops after the removal is tried again with the same context, and the second try finds the trees gone; the first one's names are kept in what the failed try left
    private static Result<BlockResult> Answer(BlockContext context, Result<BoardSettled?> settled)
    {
        var earlier = Names(context.FailureOutput?[BoardSettled.RemovedField]?.ToJsonString());
        if (!settled.IsError)
        {
            return ToResult(settled.Value, earlier);
        }

        var late = settled.Error.Extensions?.FirstOrDefault(static m => string.Equals(m.Key, BoardSettled.RemovedField, StringComparison.Ordinal)).Value;
        string[] removed = [.. earlier, .. Names(late is { ValueKind: JsonValueKind.Array } names ? names.GetRawText() : null)];
        if (removed.Length > 0)
        {
            context.LeaveFailureOutput(new JsonObject { [BoardSettled.RemovedField] = Texts(removed) });
        }

        return settled.Error;
    }

    private static string[] Names(string? array) =>
        array is not null && JsonNode.Parse(array) is JsonArray names ? [.. names.Select(static name => name?.GetValue<string>()).OfType<string>()] : [];

    private static BlockResult ToResult(BoardSettled? settled, string[] earlier) => settled is null
        ? new BlockResult(new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
        {
            ["cardId"] = string.Empty,
            ["column"] = string.Empty,
            [BoardSettled.RemovedField] = Texts(earlier),
            ["keptWorktrees"] = new JsonArray(),
            ["changed"] = false,
            ["note"] = string.Empty,
        })
        : new BlockResult(new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
        {
            ["cardId"] = string.IsNullOrEmpty(settled.Note) ? settled.Card.Value : string.Empty,
            ["column"] = settled.Column,
            [BoardSettled.RemovedField] = Texts([.. earlier, .. settled.Removed]),
            ["keptWorktrees"] = Texts(settled.Kept),
            ["changed"] = settled.Changed,
            ["note"] = settled.Note,
        });

    private static JsonArray Texts(IReadOnlyList<string> texts) => new([.. texts.Select(static text => (JsonNode?)JsonValue.Create(text))]);
}
