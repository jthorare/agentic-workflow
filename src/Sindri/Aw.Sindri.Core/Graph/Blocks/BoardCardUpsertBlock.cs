using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>The 'board_card_upsert' block: adds or updates a board card through the same handler as 'sindri board card add' and exposes its cardId, boardId, column, version and changed flag.</summary>
/// <param name="boards">The board write port (fenced by <see cref="GraphFence.BoardWrites"/> during test runs).</param>
public sealed class BoardCardUpsertBlock(IBoardWritePort boards) : IGraphBlock
{
    // the card takes at most 8,000 characters; an agent's longer text is cut here, so the card still gets the start of it
    private const int MaxNotes = 8_000;
    private const string CutMark = "\n(cut)";

    private static readonly BlockOutputs _outputs = new(new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["cardId"] = "string",
        ["boardId"] = "string",
        ["column"] = "string",
        ["version"] = "number",
        ["changed"] = "boolean",
    });

    /// <inheritdoc />
    public string Type => "board_card_upsert";

    /// <inheritdoc />
    public string Title => "Upsert board card";

    /// <inheritdoc />
    public BlockGroup Group => BlockGroup.Outputs;

    /// <inheritdoc />
    public bool IsTrigger => false;

    /// <inheritdoc />
    public BlockSchema Config { get; } = new([
        new("board", BlockFieldType.Text, Caption: "Board ID"),
        new("title", BlockFieldType.Text, Caption: "Title"),
        new("column", BlockFieldType.Text, Required: false, Caption: "Column"),
        new("linearIssue", BlockFieldType.Text, Required: false, Caption: "Linear issue ID"),
        new("issueKey", BlockFieldType.Text, Required: false, Caption: "Issue key"),
        new("workspace", BlockFieldType.Text, Required: false, Caption: "Workspace"),
        new("localKey", BlockFieldType.Text, Required: false, Caption: "Local key"),
        new("notes", BlockFieldType.Text, Required: false, Caption: "Notes"),
    ]);

    /// <inheritdoc />
    public string Example => """{"board":"{{trigger.payload.boardId}}","title":"Track {{trigger.payload.title}}"}""";

    /// <inheritdoc />
    public BlockOutputs OutputsFor(JsonObject config) => _outputs;

    /// <inheritdoc />
    public IReadOnlyList<(string Field, string Problem)> CheckConfig(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var problems = new List<(string Field, string Problem)>();
        var board = config["board"];
        if (board is not JsonValue bv || !bv.TryGetValue<string>(out var boardText) || (!ConfigValues.IsReference(boardText) && !BoardId.TryFrom(boardText.Trim(), out _)))
        {
            problems.Add(("board", "Use a board ID or a reference to one"));
        }

        var linear = ConfigValues.Text(config["linearIssue"]);
        var local = ConfigValues.Text(config["localKey"]);
        if (!string.IsNullOrWhiteSpace(linear) && !string.IsNullOrWhiteSpace(local))
        {
            problems.Add(("localKey", "Set either 'linearIssue' or 'localKey', not both"));
        }

        return problems;
    }

    /// <inheritdoc />
    public async ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var boardText = ConfigValues.Text(context.Config["board"])?.Trim();
        if (string.IsNullOrEmpty(boardText) || !BoardId.TryFrom(boardText, out var boardId))
        {
            return SindriErrors.GraphBlockFailed.With("board_card_upsert needs a valid 'board' ID");
        }

        var title = ConfigValues.Text(context.Config["title"])?.Trim();
        if (string.IsNullOrEmpty(title))
        {
            return SindriErrors.GraphBlockFailed.With("board_card_upsert needs a non-empty 'title'");
        }

        var card = new BoardCardToUpsert(
            boardId,
            title,
            TrimOrNull(context.Config["column"]),
            TrimOrNull(context.Config["linearIssue"]),
            TrimOrNull(context.Config["issueKey"]),
            TrimOrNull(context.Config["workspace"]),
            TrimOrNull(context.Config["localKey"]),
            Cut(TrimOrNull(context.Config["notes"])));
        var made = await boards.UpsertCard(card, cancellationToken).ConfigureAwait(false);
        if (made.IsError)
        {
            return made.Error;
        }

        return new BlockResult(new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
        {
            ["cardId"] = made.Value.CardId.Value,
            ["boardId"] = made.Value.BoardId.Value,
            ["column"] = made.Value.Column,
            ["version"] = made.Value.Version,
            ["changed"] = made.Value.Changed,
        });
    }

    private static string? Cut(string? notes) => notes is { Length: > MaxNotes } ? string.Concat(notes.AsSpan(0, MaxNotes - CutMark.Length), CutMark) : notes;

    private static string? TrimOrNull(JsonNode? node) => ConfigValues.Text(node) is { } text && !string.IsNullOrWhiteSpace(text) ? text.Trim() : null;
}
