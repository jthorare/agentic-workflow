using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// The 'linear_move_state' block (boards spec REQ-9, REQ-10): moves the Linear issue of the run's card to a named state of its team. The config has no issue field on purpose: a run can only move
/// the issue of the card it is bound to, so every move passes that card's hands-off check.
/// </summary>
public sealed class LinearMoveStateBlock(ILinearStatePort linear) : IGraphBlock
{
    /// <summary>The block's type name.</summary>
    public const string TypeName = "linear_move_state";

    private static readonly BlockOutputs _outputs = new(new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [LinearStateMoved.IssueField] = "string",
        ["state"] = "string",
        ["moved"] = "boolean",
        [LinearStateMoved.SeenField] = "string",
    });

    /// <inheritdoc />
    public string Type => TypeName;

    /// <inheritdoc />
    public string Title => "Move Linear issue";

    /// <inheritdoc />
    public BlockGroup Group => BlockGroup.Outputs;

    /// <inheritdoc />
    public string Effect => GraphEffect.Checked;

    /// <inheritdoc />
    public bool IsTrigger => false;

    /// <inheritdoc />
    public BlockSchema Config { get; } = new([
        new("state", BlockFieldType.Text, Caption: "Move to", Presets: [new("In Progress", "In Progress"), new("In Review", "In Review"), new("Done", "Done")]),
    ]);

    /// <inheritdoc />
    public string Example => """{"state":"In Review"}""";

    /// <inheritdoc />
    public BlockOutputs OutputsFor(JsonObject config) => _outputs;

    /// <inheritdoc />
    public IReadOnlyList<(string Field, string Problem)> CheckConfig(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return ConfigValues.Text(config["state"]) is { } text && !ConfigValues.IsReference(text) && string.IsNullOrWhiteSpace(text)
            ? [("state", "is empty; write a Linear state name such as 'In Review'")]
            : [];
    }

    /// <inheritdoc />
    public async ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var state = ConfigValues.Text(context.Config["state"])?.Trim();
        if (string.IsNullOrEmpty(state))
        {
            return SindriErrors.GraphBlockFailed.With("linear_move_state needs a non-empty 'state', such as 'In Review'");
        }

        var moved = await linear.Move(new LinearStateMove(context.RunId, context.Node, context.Item ?? 0, state), cancellationToken).ConfigureAwait(false);
        if (moved.IsError)
        {
            LeaveSeen(context, moved.Error);
            return moved.Error;
        }

        return new BlockResult(new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
        {
            [LinearStateMoved.IssueField] = moved.Value.Issue,
            ["state"] = moved.Value.State,
            ["moved"] = moved.Value.Moved,
            [LinearStateMoved.SeenField] = moved.Value.SeenState,
        });
    }

    // why: a re-run reads what this attempt saw from the stored output, so a person's later change stays a conflict instead of being overwritten
    private static void LeaveSeen(BlockContext context, Error error)
    {
        if (Member(error, LinearStateMoved.IssueField) is { } issue && Member(error, LinearStateMoved.SeenField) is { } seen)
        {
            context.LeaveFailureOutput(new JsonObject { [LinearStateMoved.IssueField] = issue, [LinearStateMoved.SeenField] = seen });
        }
    }

    private static string? Member(Error error, string name) =>
        error.Extensions?.FirstOrDefault(m => string.Equals(m.Key, name, StringComparison.Ordinal)).Value is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;
}
