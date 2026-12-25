using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>Reads a stored card and its board at execution time by card ID or primary PR.</summary>
/// <param name="views">The board and card projections.</param>
/// <param name="ledger">The durable head, including changes the projector has not seen.</param>
/// <param name="progress">Waits for the projector to reach that head.</param>
/// <param name="pulls">Says which pull requests merged or closed, or null when nothing can.</param>
/// <param name="issues">Reads the card's issue text for a node with 'issueText'; null reads as no connected account.</param>
/// <param name="untrusted">Fences that text (source, text); needed with <paramref name="issues"/>.</param>
public sealed class BoardCardBlock(
    IViewReader views, ILedgerReader ledger, IProjectorStatus progress, IOpenPrIndex? pulls = null,
    IGitHubIssueBodyReader? issues = null, Func<string, string, string>? untrusted = null) : IGraphBlock
{
    private static readonly BlockOutputs _outputs = new(new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["cardId"] = "string",
        ["boardId"] = "string",
        ["boardRepo"] = "string?",
        ["title"] = "string",
        ["version"] = "number",
        ["handsOff"] = "boolean",
        ["notes"] = "string?",
        ["priority"] = "string?",
        ["due"] = "string?",
        ["labels"] = "string?",
        ["issueKey"] = "string?",
        ["primaryPr"] = "string?",
        ["primaryPrState"] = "string?",
        ["column"] = "string",
        ["links"] = "array",
        ["snapshot"] = "object",
        ["issueBody"] = "string",
        ["issueBodyState"] = "string",
    });

    /// <inheritdoc />
    public string Type => "board_card";

    /// <inheritdoc />
    public string Title => "Board card";

    /// <inheritdoc />
    public BlockGroup Group => BlockGroup.Data;

    /// <inheritdoc />
    public bool IsTrigger => false;

    /// <inheritdoc />
    public BlockSchema Config { get; } = new([
        new("cardId", BlockFieldType.Text, Required: false, Caption: "Card ID"),
        new("pr", BlockFieldType.Text, Required: false, Caption: "Pull request"),
        new("issueText", BlockFieldType.Boolean, Required: false, Caption: "Read the issue's text"),
    ]);

    /// <inheritdoc />
    public string Example => """{"cardId":"{{trigger.payload.cardId}}"}""";

    /// <inheritdoc />
    public BlockOutputs OutputsFor(JsonObject config) => _outputs;

    /// <inheritdoc />
    public IReadOnlyList<(string Field, string Problem)> CheckConfig(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var cid = TextOf(config, "cardId");
        var pr = TextOf(config, "pr");
        if (cid is null && pr is null)
        {
            return [("cardId", "Use a board card ID, a pull request ('owner/repo#number'), or a reference to one")];
        }

        if (cid is not null && !ConfigValues.IsReference(cid) && !BoardCardId.TryFrom(cid, out _))
        {
            return [("cardId", "Use a board card ID or a reference to one")];
        }

        return pr is not null && !ConfigValues.IsReference(pr) && !BoardPr.TryParse(pr, out _, out _)
            ? [("pr", "Use a pull request as 'owner/repo#number' or a reference to one")]
            : [];
    }

    private static string? TextOf(JsonObject config, string field) =>
        config[field] is JsonValue v && v.TryGetValue<string>(out var s) && !string.IsNullOrWhiteSpace(s) ? s : null;

    /// <inheritdoc />
    public async ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var lookup = ParseLookup(context.Config);
        if (lookup.IsError)
        {
            return lookup.Error;
        }

        var ready = await Ready(cancellationToken).ConfigureAwait(false);
        return ready.IsError ? ready.Error : await Read(lookup.Value, BoardCardIssueText.Asked(context.Config), cancellationToken).ConfigureAwait(false);
    }

    private static Result<(BoardCardId? Id, string? Pr)> ParseLookup(JsonObject config)
    {
        if (config["cardId"] is JsonValue idVal && idVal.TryGetValue<string>(out var idText) && !string.IsNullOrWhiteSpace(idText))
        {
            return BoardCardId.TryFrom(idText, out var id)
                ? (id, null)
                : SindriErrors.GraphBlockFailed.With("board_card needs a valid cardId");
        }

        if (config["pr"] is JsonValue prVal && prVal.TryGetValue<string>(out var prText) && !string.IsNullOrWhiteSpace(prText))
        {
            return BoardPr.TryParse(prText, out var repo, out var number)
                ? (null, BoardPr.Format(repo, number))
                : SindriErrors.GraphBlockFailed.With($"board_card needs a valid pull request ('owner/repo#number'), got '{prText}'");
        }

        return SindriErrors.GraphBlockFailed.With("board_card needs a valid cardId or pr");
    }

    // Sample once. Waiting for a moving head can starve a busy workflow, but the projector's cached head can miss a pause.
    private async ValueTask<Result<Unit>> Ready(CancellationToken cancellationToken)
    {
        var head = await ledger.Head(cancellationToken).ConfigureAwait(false);
        if (head.IsError)
        {
            return head.Error;
        }

        var reached = await progress.WaitFor(head.Value, TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(false);
        if (reached.IsError)
        {
            return reached.Error;
        }

        var state = await views.State(cancellationToken).ConfigureAwait(false);
        return state.IsError ? state.Error : state.Value switch
        {
            { StalledAt: not null } => SindriErrors.ViewsStalled.With("Board views are stalled"),
            null or { Rebuilding: true } => SindriErrors.ViewsRebuilding.With("Board views are missing or rebuilding"),
            { } now when now.Cursor < head.Value => SindriErrors.ViewsBehind.With("Board views fell behind the sampled ledger head"),
            _ => Unit.Value,
        };
    }

    private async ValueTask<Result<BlockResult>> Read((BoardCardId? Id, string? Pr) lookup, bool issueText, CancellationToken cancellationToken)
    {
        var found = await FindCard(lookup, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var card = found.Value;
        var board = await views.Get<BoardRow>(ViewNames.Boards, card.Board.Value, cancellationToken).ConfigureAwait(false);
        if (board.IsError || board.Value is null)
        {
            return board.IsError ? board.Error : SindriErrors.GraphBlockFailed.With($"No board for card '{card.Id.Value}'");
        }

        var lines = await views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, card.Id.Value, cancellationToken).ConfigureAwait(false);
        if (lines.IsError)
        {
            return lines.Error;
        }

        var outputs = new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
        {
            ["cardId"] = card.Id.Value,
            ["boardId"] = card.Board.Value,
            ["boardRepo"] = board.Value.Repo,
            ["title"] = card.Title,
            ["version"] = card.Version,
            ["handsOff"] = card.HandsOff,
            ["notes"] = card.Notes,
            ["priority"] = card.Priority,
            ["due"] = card.Due,
            ["labels"] = card.Labels,
            ["issueKey"] = card.IssueKey,
            ["primaryPr"] = card.PrimaryPr,
            ["primaryPrState"] = await PrState(card.PrimaryPr, cancellationToken).ConfigureAwait(false),
            ["column"] = card.Column,
            ["links"] = LinksJson(card, lines.Value),
        };
        await AddSnapshotThenIssueText(outputs, card, board.Value.Repo, issueText, cancellationToken).ConfigureAwait(false);
        return new BlockResult(outputs);
    }

    // why: added after the snapshot, so an issue edited between two reads, or GitHub being away, is not "the card changed"
    private async ValueTask AddSnapshotThenIssueText(Dictionary<string, JsonNode?> outputs, BoardCardRow card, string? repo, bool asked, CancellationToken cancellationToken)
    {
        outputs["snapshot"] = new JsonObject(outputs.Select(static pair => KeyValuePair.Create(pair.Key, pair.Value?.DeepClone())));
        var (body, state) = asked
            ? await BoardCardIssueText.ForCard(issues, untrusted, card.IssueKey, repo, cancellationToken).ConfigureAwait(false)
            : (string.Empty, "not-asked");
        outputs["issueBody"] = body;
        outputs["issueBodyState"] = state;
    }

    // "merged", "closed", or null for open and for a pull request nothing can say anything about
    private async ValueTask<string?> PrState(string? pr, CancellationToken cancellationToken)
    {
        if (pr is null || pulls is null || !BoardPr.TryParse(pr, out var repo, out var number))
        {
            return null;
        }

        var key = BoardPr.Format(repo, number);
        var closed = await pulls.Closed([key], cancellationToken).ConfigureAwait(false);
        if (closed.IsError || closed.Value is not { } known || !known.TryGetValue(key, out var pull))
        {
            return null;
        }

        return pull.Merged ? "merged" : "closed";
    }

    private static JsonArray LinksJson(BoardCardRow card, IReadOnlyList<BoardCardHistoryRow> lines) =>
        [
            .. BoardCardDetail.Of(card, lines).Links.Select(static l => (JsonNode)new JsonObject
            {
                ["kind"] = l.Kind,
                ["reference"] = l.Reference,
                ["primary"] = l.Primary,
                ["from"] = l.From,
            }),
        ];

    private async ValueTask<Result<BoardCardRow>> FindCard((BoardCardId? Id, string? Pr) lookup, CancellationToken cancellationToken)
    {
        if (lookup.Id is { } id)
        {
            var byId = await views.Get<BoardCardRow>(ViewNames.BoardCards, id.Value, cancellationToken).ConfigureAwait(false);
            return byId.IsError ? byId.Error : byId.Value ?? (Result<BoardCardRow>)SindriErrors.GraphBlockFailed.With($"No stored card '{id.Value}'");
        }

        var byPr = await views.Where<BoardCardRow>(ViewNames.BoardCards, ViewColumn.PrimaryPr, lookup.Pr ?? string.Empty, cancellationToken).ConfigureAwait(false);
        if (byPr.IsError)
        {
            return byPr.Error;
        }

        // why: a removed card is off its board, so it is neither the PR's card nor a second one
        BoardCardRow[] bound = [.. byPr.Value.Where(static c => !c.Removed)];
        return bound.Length == 1
            ? bound[0]
            : SindriErrors.GraphBlockFailed.With(bound.Length == 0 ? $"No stored card bound to pull request '{lookup.Pr}'" : $"Multiple cards bound to pull request '{lookup.Pr}'");
    }
}
