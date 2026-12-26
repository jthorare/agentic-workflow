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

    private const int MaxFindings = 30;
    private const int MaxTextCharacters = 1000;
    private const int MaxPathCharacters = 300;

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
    public async ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var review = context.Config["review"] as JsonObject;
        var verdict = ConfigValues.Text(review?["verdict"]);
        if (review is null || verdict is not ("pass" or "needsChanges"))
        {
            return SindriErrors.GraphBlockFailed.With("the reviewer gave no verdict 'pass' or 'needsChanges'");
        }

        var read = await pulls.Get(PrWaitBlock.LinkOf(ConfigValues.Text(context.Config["pull"]) ?? string.Empty), cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var head = ConfigValues.Text(context.Config["head"]) ?? string.Empty;
        var findings = (review["findings"] as JsonArray ?? []).OfType<JsonObject>().Select(Finding).OfType<(int Rank, JsonObject Node)>().OrderBy(static f => f.Rank).ToList();
        var result = new JsonObject
        {
            ["pull"] = read.Value.Link,
            ["head"] = head,
            ["moved"] = !string.Equals(read.Value.HeadSha, head, StringComparison.OrdinalIgnoreCase),
            ["verdict"] = verdict,
            ["findings"] = new JsonArray([.. findings.Take(MaxFindings).Select(static f => (JsonNode)f.Node)]),
            ["more"] = Math.Max(0, findings.Count - MaxFindings),
        };
        return new BlockResult(new Dictionary<string, JsonNode?>(StringComparer.Ordinal) { ["result"] = result });
    }

    // why: a model wrote it: only these four fields go out, in one shape, and an entry without text says nothing
    private (int Rank, JsonObject Node)? Finding(JsonObject found)
    {
        if (ConfigValues.Text(found["text"]) is not { Length: > 0 } text)
        {
            return null;
        }

        var severity = ConfigValues.Text(found["severity"]);
        var rank = severity switch { "blocking" => 0, "suggestion" => 2, _ => 1 };
        var node = new JsonObject
        {
            ["path"] = ConfigValues.Text(found["path"]) is { Length: > 0 } path ? Short(path, MaxPathCharacters) : null,
            ["line"] = found["line"] is JsonValue value && value.TryGetValue<int>(out var line) ? line : null,
            ["severity"] = rank switch { 0 => "blocking", 2 => "suggestion", _ => "issue" },
            ["text"] = Short(text, MaxTextCharacters),
        };
        return (rank, node);
    }

    // why: redacted before it is cut, so a cut never leaves half a secret
    private string Short(string text, int most)
    {
        var clean = scrubber.Scrub(text);
        return clean.Length > most ? clean[..most] + "..." : clean;
    }
}
