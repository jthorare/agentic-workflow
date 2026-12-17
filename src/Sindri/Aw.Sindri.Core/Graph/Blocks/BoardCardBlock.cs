using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>Reads a stored card and its board at execution time, without handing free-form titles to later steps.</summary>
/// <param name="views">The board and card projections.</param>
/// <param name="ledger">The durable head, including changes the projector has not seen.</param>
/// <param name="progress">Waits for the projector to reach that head.</param>
public sealed class BoardCardBlock(IViewReader views, ILedgerReader ledger, IProjectorStatus progress) : IGraphBlock
{
    private static readonly BlockOutputs _outputs = new(new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["cardId"] = "string",
        ["boardId"] = "string",
        ["boardRepo"] = "string?",
        ["version"] = "number",
        ["handsOff"] = "boolean",
        ["issueKey"] = "string?",
        ["primaryPr"] = "string?",
        ["column"] = "string",
        ["snapshot"] = "object",
    });

    /// <inheritdoc />
    public string Type => "board_card";

    /// <inheritdoc />
    public string Title => "Board card";

    /// <inheritdoc />
    public BlockGroup Group => BlockGroup.Data;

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
        var id = config["cardId"];
        return id is JsonValue value && value.TryGetValue<string>(out var text) && (ConfigValues.IsReference(text) || BoardCardId.TryFrom(text, out _))
            ? []
            : [("cardId", "Use a board card ID or a reference to one")];
    }

    /// <inheritdoc />
    public async ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Config["cardId"] is not JsonValue value || !value.TryGetValue<string>(out var text) || !BoardCardId.TryFrom(text, out var id))
        {
            return SindriErrors.GraphBlockFailed.With("board_card needs a valid cardId");
        }

        var ready = await Ready(cancellationToken).ConfigureAwait(false);
        return ready.IsError ? ready.Error : await Read(id, cancellationToken).ConfigureAwait(false);
    }

    // Sample once. Waiting for a moving head can starve a busy workflow, but the projector's cached head can miss a pause.
    private async ValueTask<Result<Unit>> Ready(CancellationToken cancellationToken)
    {
        var head = await ledger.Head(cancellationToken).ConfigureAwait(false);
        if (head.IsError)
        {
            return head.Error;
        }

        var reached = await progress.WaitFor(head.Value, TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(false);
        if (reached.IsError)
        {
            return reached.Error;
        }

        var state = await views.State(cancellationToken).ConfigureAwait(false);
        if (state.IsError || state.Value is not { Rebuilding: false, StalledAt: null })
        {
            return state.IsError ? state.Error : SindriErrors.GraphBlockFailed.With("Board views are missing, rebuilding or stalled");
        }

        return state.Value.Cursor < head.Value
            ? SindriErrors.ViewsBehind.With("Board views fell behind the sampled ledger head")
            : Unit.Value;
    }

    private async ValueTask<Result<BlockResult>> Read(BoardCardId id, CancellationToken cancellationToken)
    {
        var found = await views.Get<BoardCardRow>(ViewNames.BoardCards, id.Value, cancellationToken).ConfigureAwait(false);
        if (found.IsError || found.Value is not { } card)
        {
            return found.IsError ? found.Error : SindriErrors.GraphBlockFailed.With($"No stored card '{id.Value}'");
        }

        var board = await views.Get<BoardRow>(ViewNames.Boards, card.Board.Value, cancellationToken).ConfigureAwait(false);
        if (board.IsError || board.Value is null)
        {
            return board.IsError ? board.Error : SindriErrors.GraphBlockFailed.With($"No board for card '{id.Value}'");
        }

        var outputs = new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
        {
            ["cardId"] = card.Id.Value,
            ["boardId"] = card.Board.Value,
            ["boardRepo"] = board.Value.Repo,
            ["version"] = card.Version,
            ["handsOff"] = card.HandsOff,
            ["issueKey"] = card.IssueKey,
            ["primaryPr"] = card.PrimaryPr,
            ["column"] = card.Column,
        };
        outputs["snapshot"] = new JsonObject(outputs.Select(static pair => KeyValuePair.Create(pair.Key, pair.Value?.DeepClone())));
        return new BlockResult(outputs);
    }
}
