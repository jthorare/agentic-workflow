using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>'proof_evaluate': branches on whether a card has a passing proof at a commit. It calls no model. With 'run' it first runs the command the owner set on the board.</summary>
/// <param name="proofs">Reads and makes the proof.</param>
public sealed class ProofEvaluateBlock(IProofGatePort proofs) : IGraphBlock
{
    /// <summary>The block's name in a spec.</summary>
    public const string TypeName = "proof_evaluate";

    /// <summary>The setting that gives a broken proof command a branch of its own.</summary>
    private const string SplitField = "toolErrorBranch";

    private const string ToolErrorBranch = "tool_error";

    private static readonly BlockOutputs _outputs = new(
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["head"] = "string",
            ["proven"] = "boolean",
            ["needsSubjective"] = "boolean",
            ["reason"] = "string",
            ["headline"] = "string",
            ["before"] = "string",
            ["after"] = "string",
            ["provenance"] = "string",
            ["failureKind"] = "string",
            ["exitCode"] = "number",
            ["stderrTail"] = "string",
        },
        ["proven", "needs_subjective", "unproven"]);

    private static readonly BlockOutputs _split = new(_outputs.Fields, [.. _outputs.BranchNames, ToolErrorBranch]);

    /// <inheritdoc />
    public string Type => TypeName;

    /// <inheritdoc />
    public string Title => "Check the card's proof";

    /// <inheritdoc />
    public BlockGroup Group => BlockGroup.Logic;

    /// <inheritdoc />
    public bool IsTrigger => false;

    /// <inheritdoc />
    public BlockSchema Config { get; } = new([
        new("cardId", BlockFieldType.Text, Caption: "Card ID"),
        new("head", BlockFieldType.Text, Required: false, Caption: "Commit to check (40 hex characters)"),
        new("run", BlockFieldType.Boolean, Required: false, Caption: "Run the board's proof command first"),
        new(SplitField, BlockFieldType.Boolean, Required: false, Caption: "Leave by 'tool_error' when the command itself is broken"),
    ]);

    /// <inheritdoc />
    public string Example => """{"cardId":"{{card.cardId}}","head":"{{pin.head}}","run":true}""";

    /// <inheritdoc />
    public BlockOutputs OutputsFor(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return IsOn(config, SplitField) ? _split : _outputs;
    }

    /// <inheritdoc />
    public IReadOnlyList<(string Field, string Problem)> CheckConfig(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return CardAndHead(config);
    }

    /// <summary>What is wrong with the card and the commit that a proof step or a merge step names.</summary>
    /// <param name="config">The node's config.</param>
    /// <returns>The problems.</returns>
    internal static List<(string Field, string Problem)> CardAndHead(JsonObject config)
    {
        var problems = new List<(string Field, string Problem)>();
        if (ConfigValues.Text(config["cardId"]) is { } card && !ConfigValues.IsReference(card) && !BoardCardId.TryFrom(card.Trim(), out _))
        {
            problems.Add(("cardId", "Use a card ID or a reference to one"));
        }

        if (ConfigValues.Text(config["head"]) is { } head && !ConfigValues.IsReference(head) && !FixProof.IsCommit(head.Trim()))
        {
            problems.Add(("head", "Use a whole commit hash or a reference to one"));
        }

        return problems;
    }

    /// <inheritdoc />
    public async ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!BoardCardId.TryFrom(ConfigValues.Text(context.Config["cardId"])?.Trim() ?? string.Empty, out var card))
        {
            return SindriErrors.GraphBlockFailed.With("proof_evaluate needs a valid 'cardId'");
        }

        // why not the live head instead: a 'head' that resolved to nothing means the step that pins it went wrong
        var head = ConfigValues.Text(context.Config["head"])?.Trim();
        if (context.Config.ContainsKey("head") && !FixProof.IsCommit(head))
        {
            return SindriErrors.GraphBlockFailed.With("proof_evaluate needs a whole commit hash in 'head', or no 'head' at all");
        }

        var read = await proofs.Evaluate(card, head, IsOn(context.Config, "run"), cancellationToken).ConfigureAwait(false);
        return read.IsError ? read.Error : Leave(read.Value, IsOn(context.Config, SplitField));
    }

    private static bool IsOn(JsonObject config, string field) => config[field] is JsonValue flag && flag.TryGetValue<bool>(out var on) && on;

    // why the branch is asked for: a workflow without an edge for it would end as succeeded, and its column would move the card on unproven
    private static string Branch(ProofGateReading read, bool split) =>
        read.Proven ? read.NeedsSubjective ? "needs_subjective" : "proven"
        : split && read.FailureKind == ProofFailureKind.ToolError ? ToolErrorBranch : "unproven";

    private static BlockResult Leave(ProofGateReading read, bool split) => new(
        new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
        {
            ["head"] = read.Head,
            ["proven"] = read.Proven,
            ["needsSubjective"] = read.NeedsSubjective,
            ["reason"] = read.Reason,
            ["headline"] = read.Outcome?.Headline ?? string.Empty,
            ["before"] = read.Outcome?.Before ?? string.Empty,
            ["after"] = read.Outcome?.After ?? string.Empty,
            ["provenance"] = read.Provenance ?? string.Empty,
            ["failureKind"] = ProofFailures.Name(read.FailureKind),
            ["exitCode"] = read.ExitCode,
            ["stderrTail"] = read.StderrTail,
        },
        [Branch(read, split)]);
}
