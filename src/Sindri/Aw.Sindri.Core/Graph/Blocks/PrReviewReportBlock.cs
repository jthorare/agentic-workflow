using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// The 'pr_review_report' block (issue 6774, F7): makes the one result of a review from what the reviewing agent reported: the verdict, the findings in one shape with secrets redacted,
/// the changed files the model was not shown, and whether the pull request's head moved meanwhile. An agent that failed or ran out of time, or left a file unread, is never a 'pass'. It only reads the forge.
/// </summary>
/// <param name="pulls">Reads the head as it is now.</param>
/// <param name="scrubber">Redacts the findings' text.</param>
public sealed class PrReviewReportBlock(IPullRequests pulls, ITextScrubber scrubber) : IGraphBlock
{
    /// <summary>The block's type name.</summary>
    public const string TypeName = "pr_review_report";

    private const int MaxFindings = 30;
    private const int MaxUnread = 300;
    private const string CouldNotTell = "couldNotTell";
    private const string NeedsChanges = "needsChanges";
    private const string Pass = "pass";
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
        new("unread", BlockFieldType.Text, Required: false, Caption: "Changed files left out of the diff"),
        new("diffSize", BlockFieldType.Text, Required: false, Caption: "Size of the whole diff"),
        new("diffCap", BlockFieldType.Text, Required: false, Caption: "Room for the diff"),
        new("reviewer", BlockFieldType.Text, Caption: "Reviewing step"),
    ]);

    /// <inheritdoc />
    public string Example => """{"pull":"{{head.pull}}","head":"{{head.head}}","files":"{{head.files}}","unlisted":"{{head.unlisted}}","unread":"{{head.unread}}","diffSize":"{{head.diffSize}}","diffCap":"{{head.diffCap}}","reviewer":"review"}""";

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

    // why: the reviewer is read by its name, with Peek, and not as '{{...}}' in the config: a step that failed or timed out has no outputs, and that is an answer here
    private JsonObject Judged(BlockContext context)
    {
        var reviewer = ConfigValues.Text(context.Config["reviewer"]);
        var said = ConfigValues.Text(context.Peek(reviewer + ".verdict"));
        var files = Texts(context.Config["files"]).ToList();
        var left = Texts(context.Config["unread"]).ToHashSet(StringComparer.Ordinal);
        var shown = files.Where(f => !left.Contains(f)).ToHashSet(StringComparer.Ordinal);
        var unread = said is null ? files : [.. files.Where(left.Contains)];
        var reported = context.Peek(reviewer + ".findings") as JsonArray;
        var findings = (reported ?? []).OfType<JsonObject>().Select(f => Finding(f, shown)).OfType<(int Rank, JsonObject Node)>().OrderBy(static f => f.Rank).ToList();
        var missed = Missed(context.Config, left.Count) ?? (files.Count == 0 ? "the pull request changes no file against its base" : null);
        var (verdict, reason) = Verdict(said, findings, readable: reported is not null && findings.Count == reported.Count, missed);
        return new JsonObject
        {
            ["verdict"] = verdict,
            ["reason"] = reason,
            ["findings"] = new JsonArray([.. findings.Take(MaxFindings).Select(static f => (JsonNode)f.Node)]),
            ["more"] = Math.Max(0, findings.Count - MaxFindings),
            ["unread"] = new JsonArray([.. unread.Take(MaxUnread).Select(f => (JsonNode?)Short(f, MaxPathCharacters))]),
        };
    }

    // What of the change the model did not see, in words; null when it saw all of it
    private static string? Missed(JsonObject config, int left)
    {
        var unlisted = ConfigValues.Text(config["unlisted"]) is { } more && !string.Equals(more, "0", StringComparison.Ordinal) ? more : null;
        if (left == 0 && unlisted is null)
        {
            return null;
        }

        var (size, cap) = (Number(config["diffSize"]), Number(config["diffCap"]));
        var why = size > cap
            ? string.Create(CultureInfo.InvariantCulture, $"the diff is too big: {size} characters of it and at most {cap} fit; changed files not read: {left}")
            : string.Create(CultureInfo.InvariantCulture, $"changed files not read: {left} (binary, no text diff, or text that redaction would change)");
        return unlisted is null ? why : $"{why}; {unlisted} more files are not listed";
    }

    private static long Number(JsonNode? node) => long.TryParse(ConfigValues.Text(node), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : 0;

    // why: a model says the verdict, so a 'pass' stands only when nothing speaks against it
    private static (string Verdict, string? Reason) Verdict(string? said, List<(int Rank, JsonObject Node)> findings, bool readable, string? missed) => said switch
    {
        null => (CouldNotTell, "the review step gave no answer: it failed or ran out of time"),
        NeedsChanges => (NeedsChanges, null),
        CouldNotTell => (CouldNotTell, missed ?? "the reviewer could not tell"),
        Pass when findings.Exists(static f => f.Rank < 2) => (NeedsChanges, null),
        Pass when !readable => (CouldNotTell, "the reviewer's findings could not be read"),
        Pass when missed is not null => (CouldNotTell, missed),
        Pass => (Pass, null),
        _ => (CouldNotTell, "the reviewer's verdict is none of pass, needsChanges and couldNotTell"),
    };

    private static IEnumerable<string> Texts(JsonNode? list) => (list as JsonArray ?? []).Select(ConfigValues.Text).OfType<string>();

    // why: a model wrote it: only these fields go out, in one shape, and an entry without text says nothing
    private (int Rank, JsonObject Node)? Finding(JsonObject found, HashSet<string> shown)
    {
        if (ConfigValues.Text(found["text"]) is not { Length: > 0 } text)
        {
            return null;
        }

        var severity = ConfigValues.Text(found["severity"]);
        var rank = severity switch { "blocking" => 0, "suggestion" => 2, _ => 1 };
        var named = ConfigValues.Text(found["path"]);
        var path = named is not null && shown.Contains(named) ? named : null;   // why: a path the model was not shown is no place to draw or post a finding
        var at = LineOf(found);
        var node = new JsonObject
        {
            ["path"] = path,
            ["line"] = path is null ? null : at,
            ["severity"] = rank switch { 0 => "blocking", 2 => "suggestion", _ => "issue" },
            ["text"] = Short(text, MaxTextCharacters),
        };
        if (path is null)
        {
            SayNamed(node, named, at);
        }

        if (found["comment"] is JsonValue said && said.TryGetValue<string>(out var comment) && !string.IsNullOrWhiteSpace(comment))
        {
            node["comment"] = Short(comment, MaxTextCharacters);
        }

        return (rank, node);
    }

    private static int? LineOf(JsonObject found) => found["line"] is JsonValue value && value.TryGetValue<int>(out var line) ? line : null;

    // for a person to read only, under other names: whoever places a finding reads 'path' and 'line'
    private void SayNamed(JsonObject node, string? named, int? at)
    {
        if (named is { Length: > 0 })
        {
            node["namedPath"] = Short(named, MaxPathCharacters);
            node["namedLine"] = at;
        }
    }

    // why: redacted before it is cut, so a cut never leaves half a secret
    private string Short(string text, int most)
    {
        var clean = scrubber.Scrub(text);
        return clean.Length > most ? clean[..most] + "..." : clean;
    }
}
