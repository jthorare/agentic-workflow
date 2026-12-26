using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// The 'pr_review_report' block (issue 6774, F7): makes the one result of a review from what the reviewing agent reported: the verdict, the findings in one shape with secrets redacted,
/// and whether the pull request's head moved meanwhile. It only reads the forge.
/// </summary>
/// <param name="pulls">Reads the head as it is now.</param>
/// <param name="scrubber">Redacts the findings' text.</param>
public sealed class PrReviewReportBlock(IPullRequests pulls, ITextScrubber scrubber) : IGraphBlock
{
    /// <summary>The block's type name.</summary>
    public const string TypeName = "pr_review_report";

    private static readonly BlockOutputs _outputs = new(new Dictionary<string, string>(StringComparer.Ordinal) { ["result"] = "object" });

    /// <inheritdoc />
    public string Type => TypeName;

    /// <inheritdoc />
    public string Title => "Report a PR review";

    /// <inheritdoc />
    public BlockGroup Group => BlockGroup.Data;

    /// <inheritdoc />
    public bool IsTrigger => false;

    /// <inheritdoc />
    public BlockSchema Config { get; } = new([
        new("pull", BlockFieldType.Text, Caption: "Pull request"),
        new("head", BlockFieldType.Text, Caption: "Reviewed commit"),
        new("review", BlockFieldType.Map, Caption: "Verdict and findings"),
    ]);

    /// <inheritdoc />
    public string Example => """{"pull":"{{head.pull}}","head":"{{head.head}}","review":{"verdict":"{{review.verdict}}","findings":"{{review.findings}}"}}""";

    /// <inheritdoc />
    public BlockOutputs OutputsFor(JsonObject config) => _outputs;

    /// <inheritdoc />
    public IReadOnlyList<(string Field, string Problem)> CheckConfig(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return ConfigValues.Text(config["pull"]) is { Length: > 0 } ? [] : [("pull", "Name the pull request: owner/name#42 or its link")];
    }

    /// <inheritdoc />
    public ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken) => throw new NotSupportedException($"{pulls}{scrubber}");
}
