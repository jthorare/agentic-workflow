using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// The 'pr_review_report' block (issue 6774, F7): makes the one result of a review from what the reviewing agent reported: the verdict, the findings in one shape with secrets redacted,
/// the changed files it did not read, and whether the pull request's head moved meanwhile. An agent that failed or ran out of time, or left a file unread, is never a 'pass'. It only reads the forge.
/// </summary>
/// <param name="pulls">Reads the head as it is now.</param>
/// <param name="scrubber">Redacts the findings' text.</param>
public sealed class PrReviewReportBlock(IPullRequests pulls, ITextScrubber scrubber) : IGraphBlock
{
    /// <summary>The block's type name.</summary>
    public const string TypeName = "pr_review_report";

    private const int MaxFindings = 30;
    private const int MaxUnread = 100;
    private const string CouldNotTell = "couldNotTell";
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
        new("files", BlockFieldType.Text, Caption: "Changed files"),
        new("unlisted", BlockFieldType.Text, Required: false, Caption: "Changed files not listed"),
        new("reviewer", BlockFieldType.Text, Caption: "Reviewing step"),
    ]);

    /// <inheritdoc />
    public string Example => """{"pull":"{{head.pull}}","head":"{{head.head}}","files":"{{head.files}}","unlisted":"{{head.unlisted}}","reviewer":"review"}""";

    /// <inheritdoc />
    public BlockOutputs OutputsFor(JsonObject config) => _outputs;

    /// <inheritdoc />
    public IReadOnlyList<(string Field, string Problem)> CheckConfig(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return ConfigValues.Text(config["reviewer"]) is { Length: > 0 } ? [] : [("reviewer", "Name the step whose agent reviews")];
    }

    /// <inheritdoc />
    public async ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var read = await pulls.Get(PrWaitBlock.LinkOf(ConfigValues.Text(context.Config["pull"]) ?? string.Empty), cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var head = ConfigValues.Text(context.Config["head"]) ?? string.Empty;
        var moved = !string.Equals(read.Value.HeadSha, head, StringComparison.OrdinalIgnoreCase);
        var result = Judged(context);
        result["pull"] = read.Value.Link;
        result["head"] = head;
        result["moved"] = moved;
        result["newHead"] = moved ? read.Value.HeadSha : null;
        return new BlockResult(new Dictionary<string, JsonNode?>(StringComparer.Ordinal) { ["result"] = result });
    }

    // why: the reviewer is read by its name and not as '{{...}}' in the config: a step that failed or timed out has no outputs, and that is an answer here
    private JsonObject Judged(BlockContext context)
    {
        var reviewer = ConfigValues.Text(context.Config["reviewer"]);
        var said = ConfigValues.Text(context.Resolve(reviewer + ".verdict"));
        var seen = Texts(context.Resolve(reviewer + ".read")).ToHashSet(StringComparer.Ordinal);
        var unread = Texts(context.Config["files"]).Where(f => said is null || !seen.Contains(f)).ToList();
        var unlisted = ConfigValues.Text(context.Config["unlisted"]);
        var whole = unread.Count == 0 && (unlisted is null || string.Equals(unlisted, "0", StringComparison.Ordinal));
        var verdict = said == "needsChanges" ? said : said == "pass" && whole ? said : CouldNotTell;
        var findings = (context.Resolve(reviewer + ".findings") as JsonArray ?? []).OfType<JsonObject>().Select(Finding).OfType<(int Rank, JsonObject Node)>().OrderBy(static f => f.Rank).ToList();
        return new JsonObject
        {
            ["verdict"] = verdict,
            ["findings"] = new JsonArray([.. findings.Take(MaxFindings).Select(static f => (JsonNode)f.Node)]),
            ["more"] = Math.Max(0, findings.Count - MaxFindings),
            ["unread"] = new JsonArray([.. unread.Take(MaxUnread).Select(f => (JsonNode?)Short(f, MaxPathCharacters))]),
        };
    }

    private static IEnumerable<string> Texts(JsonNode? list) => (list as JsonArray ?? []).Select(ConfigValues.Text).OfType<string>();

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
