using System.Text.Json.Nodes;
using Aw.Kernel;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>The 'manual' trigger: a run started by hand, handing on the payload it was started with.</summary>
public sealed class ManualBlock : IGraphBlock
{
    private static readonly BlockOutputs _outputs = new(new Dictionary<string, string>(StringComparer.Ordinal) { ["payload"] = "object?" });

    /// <inheritdoc />
    public string Type => "manual";

    /// <inheritdoc />
    public string Title => "When called";

    /// <inheritdoc />
    public BlockGroup Group => BlockGroup.Triggers;

    /// <inheritdoc />
    public bool IsTrigger => true;

    /// <inheritdoc />
    public BlockSchema Config { get; } = new([new(WorkflowInputs.Field, BlockFieldType.Map, Required: false, Caption: "Inputs a call must give", Advanced: true)]);

    /// <inheritdoc />
    public string Example => "{}";

    /// <inheritdoc />
    public BlockOutputs OutputsFor(JsonObject config) => _outputs;

    /// <inheritdoc />
    public IReadOnlyList<(string Field, string Problem)> CheckConfig(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return config[WorkflowInputs.Field] is JsonObject declared ? [.. WorkflowInputs.DeclarationProblems(declared).Select(static p => (WorkflowInputs.Field, p))] : [];
    }

    /// <inheritdoc />
    public ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        return ValueTask.FromResult<Result<BlockResult>>(new BlockResult(new Dictionary<string, JsonNode?>(StringComparer.Ordinal) { ["payload"] = context.Resolve("trigger") }));
    }
}
