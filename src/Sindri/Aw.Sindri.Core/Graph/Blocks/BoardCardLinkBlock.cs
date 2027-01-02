using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>The 'board_card_link' block: links a PR, evidence doc, run, session, or branch onto a board card through <see cref="IBoardWritePort"/>.</summary>
/// <param name="boards">The board write port (fenced by <see cref="GraphFence.BoardWrites"/> during test runs).</param>
public sealed partial class BoardCardLinkBlock(IBoardWritePort boards) : IGraphBlock
{
    internal const string TypeName = "board_card_link";

    private static readonly BlockOutputs _outputs = new(new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["cardId"] = "string",
        ["version"] = "number",
        ["primaryPr"] = "string",
        ["changed"] = "boolean",
    });

    /// <inheritdoc />
    public string Type => TypeName;

    /// <inheritdoc />
    public string Title => "Link board card";

    /// <inheritdoc />
    public BlockGroup Group => BlockGroup.Outputs;

    /// <inheritdoc />
    public bool IsTrigger => false;

    /// <inheritdoc />
    public BlockSchema Config { get; } = new([
        new("cardId", BlockFieldType.Text, Caption: "Card ID"),
        new("kind", BlockFieldType.Text, Caption: "Link kind", Choices: [new("pr", "PR"), new("evidence", "Evidence"), new("run", "Run"), new("session", "Session"), new("branch", "Branch")]),
        new("reference", BlockFieldType.Text, Caption: "Reference"),
        new("primary", BlockFieldType.Boolean, Required: false, Caption: "Primary PR"),
        new("from", BlockFieldType.Text, Required: false, Caption: "Provenance label"),
    ]);

    /// <inheritdoc />
    public string Example => """{"cardId":"{{card.cardId}}","kind":"pr","reference":"{{build.pr}}","primary":true}""";

    /// <inheritdoc />
    public BlockOutputs OutputsFor(JsonObject config) => _outputs;

    /// <inheritdoc />
    public IReadOnlyList<(string Field, string Problem)> CheckConfig(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var problems = new List<(string Field, string Problem)>();
        var cardText = ConfigValues.Text(config["cardId"]);
        if (string.IsNullOrWhiteSpace(cardText) || (!ConfigValues.IsReference(cardText) && !BoardCardId.TryFrom(cardText.Trim(), out _)))
        {
            problems.Add(("cardId", "Use a card ID or a reference to one"));
        }

        var kindText = ConfigValues.Text(config["kind"]);
        if (string.IsNullOrWhiteSpace(kindText) || (!ConfigValues.IsReference(kindText) && ParseKind(kindText) is null))
        {
            problems.Add(("kind", "Use one of: pr, evidence, run, session, branch"));
        }

        if (string.IsNullOrWhiteSpace(ConfigValues.Text(config["reference"])))
        {
            problems.Add(("reference", "Give a non-empty link reference"));
        }

        return problems;
    }

    /// <inheritdoc />
    public async ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var parsed = ParseLink(context.Config);
        if (parsed.IsError)
        {
            return parsed.Error;
        }

        var linked = await boards.LinkCard(parsed.Value with { Run = context.RunId }, cancellationToken).ConfigureAwait(false);
        if (linked.IsError)
        {
            return linked.Error;
        }

        return new BlockResult(new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
        {
            ["cardId"] = linked.Value.CardId.Value,
            ["version"] = linked.Value.Version,
            ["primaryPr"] = linked.Value.PrimaryPr ?? string.Empty,
            ["changed"] = linked.Value.Changed,
        });
    }

    private static Result<BoardCardToLink> ParseLink(JsonObject config)
    {
        if (TrimOrNull(config["cardId"]) is not { } cardText || !BoardCardId.TryFrom(cardText, out var cardId))
        {
            return SindriErrors.GraphBlockFailed.With("board_card_link needs a valid 'cardId'");
        }

        if (ParseKind(ConfigValues.Text(config["kind"])) is not { } kind)
        {
            return SindriErrors.GraphBlockFailed.With("board_card_link 'kind' must be one of: pr, evidence, run, session, branch");
        }

        if (TrimOrNull(config["reference"]) is not { } rawRef)
        {
            return SindriErrors.GraphBlockFailed.With("board_card_link needs a non-empty 'reference'");
        }

        var reference = NormalizeReference(kind, rawRef);
        var primary = kind == BoardCardLinkKind.Pr && IsTrue(config["primary"]);
        return new BoardCardToLink(cardId, kind, reference, primary, TrimOrNull(config["from"]));
    }

    private static string? TrimOrNull(JsonNode? node) =>
        ConfigValues.Text(node) is { } text && !string.IsNullOrWhiteSpace(text) ? text.Trim() : null;

    private static string NormalizeReference(BoardCardLinkKind kind, string raw) =>
        kind == BoardCardLinkKind.Pr ? NormalizePrReference(raw) : raw;

    private static bool IsTrue(JsonNode? node) => node is JsonValue pv && pv.TryGetValue<bool>(out var flag) && flag;

    internal static string NormalizePrReference(string raw)
    {
        if (BoardPr.TryParse(raw, out var repo, out var number))
        {
            return BoardPr.Format(repo, number);
        }

        var match = GitHubPullUrl.Match(raw);
        if (match.Success && int.TryParse(match.Groups["number"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) && parsed > 0)
        {
            return BoardPr.Format($"{match.Groups["owner"].Value}/{match.Groups["repo"].Value}", parsed);
        }

        return raw;
    }

    private static BoardCardLinkKind? ParseKind(string? text) => text?.Trim().ToLowerInvariant() switch
    {
        "pr" => BoardCardLinkKind.Pr,
        "evidence" => BoardCardLinkKind.Evidence,
        "run" => BoardCardLinkKind.Run,
        "session" => BoardCardLinkKind.Session,
        "branch" => BoardCardLinkKind.Branch,
        _ => null,
    };

    [GeneratedRegex("^https?://[^/]+/(?<owner>[A-Za-z0-9][A-Za-z0-9._-]{0,99})/(?<repo>[A-Za-z0-9._-]{1,100})/pull/(?<number>[0-9]+)(?:/.*|\\?.*|#.*)?\\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex GitHubPullUrl { get; }
}
