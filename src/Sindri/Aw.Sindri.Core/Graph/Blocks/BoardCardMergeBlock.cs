using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>'board_card_merge': merges a card's proven and reviewed pull request, on the owner's answer to an 'ask_owner' step or on the board's own permission.</summary>
/// <param name="merges">Checks and merges.</param>
public sealed class BoardCardMergeBlock(IBoardMergePort merges) : IGraphBlock
{
    /// <summary>The block's name in a spec.</summary>
    public const string TypeName = "board_card_merge";

    private const string DefaultApproval = "merge";

    private static readonly BlockOutputs _outputs = new(
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["merged"] = "boolean",
            ["pull"] = "string",
            ["head"] = "string",
            ["by"] = "string",
            ["reason"] = "string",
        },
        ["merged", "held"]);

    /// <inheritdoc />
    public string Type => TypeName;

    /// <inheritdoc />
    public string Title => "Merge board card";

    /// <inheritdoc />
    public BlockGroup Group => BlockGroup.Outputs;

    /// <inheritdoc />
    public bool IsTrigger => false;

    /// <inheritdoc />
    public BlockSchema Config { get; } = new([
        new("cardId", BlockFieldType.Text, Caption: "Card ID"),
        new("head", BlockFieldType.Text, Caption: "Proven commit (40 hex characters)"),
        new("approvalNode", BlockFieldType.Text, Required: false, Caption: "The ask_owner step that asked"),
        new("approveChoice", BlockFieldType.Text, Required: false, Caption: "Answer that approves", Advanced: true),
    ]);

    /// <inheritdoc />
    public string Example => """{"cardId":"{{card.cardId}}","head":"{{pin.head}}","approvalNode":"approve_merge"}""";

    /// <inheritdoc />
    public BlockOutputs OutputsFor(JsonObject config) => _outputs;

    /// <inheritdoc />
    public IReadOnlyList<(string Field, string Problem)> CheckConfig(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var problems = ProofEvaluateBlock.CardAndHead(config);

        // why written out: a reference that resolves to nothing would turn an owner-approved merge into an automatic one
        if (config.ContainsKey("approvalNode") && Node(config) is null)
        {
            problems.Add(("approvalNode", "must be the id of an ask_owner step written out, not a reference"));
        }

        return problems;
    }

    /// <inheritdoc />
    public async ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var asked = Asked(context);
        if (asked.IsError)
        {
            return asked.Error;
        }

        var merged = await merges.Merge(asked.Value, cancellationToken).ConfigureAwait(false);
        return merged.IsError ? merged.Error : new BlockResult(
            new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
            {
                ["merged"] = merged.Value.Merged,
                ["pull"] = merged.Value.Pull,
                ["head"] = merged.Value.Head,
                ["by"] = merged.Value.By,
                ["reason"] = merged.Value.Reason,
            },
            [merged.Value.Merged ? "merged" : "held"]);
    }

    private static Result<BoardCardToMerge> Asked(BlockContext context)
    {
        if (!BoardCardId.TryFrom(ConfigValues.Text(context.Config["cardId"])?.Trim() ?? string.Empty, out var card))
        {
            return SindriErrors.GraphBlockFailed.With("board_card_merge needs a valid 'cardId'");
        }

        if (ConfigValues.Text(context.Config["head"])?.Trim() is not { } head || !FixProof.IsCommit(head))
        {
            return SindriErrors.GraphBlockFailed.With("board_card_merge needs the whole commit hash that was proven in 'head'");
        }

        var node = Node(context.RawConfig);
        return Unusable(context, node) is { } why
            ? SindriErrors.GraphBlockFailed.With(why)
            : new BoardCardToMerge(context.RunId, card, head, node,
                ConfigValues.Text(context.Config["approveChoice"]) is { Length: > 0 } chosen ? chosen : DefaultApproval);
    }

    private static string? Unusable(BlockContext context, NodeId? node) =>
        node is null && context.RawConfig.ContainsKey("approvalNode") ? "board_card_merge needs 'approvalNode' written out, or no 'approvalNode' at all"
        : node is not null && context.Item is not null ? "one answer can't approve the merges of a for_each; merge outside the loop"
        : null;

    private static NodeId? Node(JsonObject config) =>
        ConfigValues.Text(config["approvalNode"])?.Trim() is { Length: > 0 } text && !ConfigValues.IsReference(text) && NodeId.TryFrom(text, out var node)
            ? node : null;
}
