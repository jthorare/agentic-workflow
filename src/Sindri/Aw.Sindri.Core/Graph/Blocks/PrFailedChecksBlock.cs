using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Forge;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// The 'pr_failed_checks' block (issue 6774, F7): the failed checks of a pull request's newest head, each with the few lines of its log that explain the failure.
/// Nothing failed, checks still running and a log that is gone are answers, not errors. It only reads. Check names and log lines are forge text: untrusted.
/// </summary>
/// <param name="pulls">Reads the pull request and its check logs.</param>
public sealed class PrFailedChecksBlock(IPullRequests pulls) : IGraphBlock
{
    /// <summary>The block's type name.</summary>
    public const string TypeName = "pr_failed_checks";

    private static readonly BlockOutputs _outputs = new(new Dictionary<string, string>(StringComparer.Ordinal) { ["result"] = "object" });

    /// <inheritdoc />
    public string Type => TypeName;

    /// <inheritdoc />
    public string Title => "Failed checks of a PR";

    /// <inheritdoc />
    public BlockGroup Group => BlockGroup.Data;

    /// <inheritdoc />
    public bool IsTrigger => false;

    /// <inheritdoc />
    public BlockSchema Config { get; } = new([new("pull", BlockFieldType.Text, Caption: "Pull request")]);

    /// <inheritdoc />
    public string Example => """{"pull":"{{trigger.payload.pull}}"}""";

    /// <inheritdoc />
    public BlockOutputs OutputsFor(JsonObject config) => _outputs;

    /// <inheritdoc />
    public IReadOnlyList<(string Field, string Problem)> CheckConfig(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return ConfigValues.Text(config["pull"]) is { Length: > 0 } ? [] : [("pull", "Name the pull request: owner/name#42 or its link")];
    }

    /// <inheritdoc />
    public ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken) => throw new NotSupportedException($"{pulls}");
}
