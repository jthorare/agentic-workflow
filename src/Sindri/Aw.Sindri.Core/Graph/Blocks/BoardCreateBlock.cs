using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>The 'board_create' block: creates a Sindri board through the same handler as 'sindri board create' and exposes its id, name and repo.</summary>
/// <param name="boards">The board write port (fenced by <see cref="GraphFence.BoardWrites"/> during test runs).</param>
public sealed class BoardCreateBlock(IBoardWritePort boards) : IGraphBlock
{
    private static readonly BlockOutputs _outputs = new(new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["boardId"] = "string",
        ["name"] = "string",
        ["repo"] = "string?",
        ["projectKey"] = "string?",
    });

    /// <inheritdoc />
    public string Type => "board_create";

    /// <inheritdoc />
    public string Title => "Create board";

    /// <inheritdoc />
    public BlockGroup Group => BlockGroup.Outputs;

    /// <inheritdoc />
    public bool IsTrigger => false;

    /// <inheritdoc />
    public BlockSchema Config { get; } = new([
        new("name", BlockFieldType.Text, Caption: "Name"),
        new("repo", BlockFieldType.Text, Required: false, Caption: "Repository"),
        new("projectKey", BlockFieldType.Text, Required: false, Caption: "Linear project"),
        new("columns", BlockFieldType.TextList, Required: false, Caption: "Columns"),
    ]);

    /// <inheritdoc />
    public string Example => """{"name":"Release board"}""";

    /// <inheritdoc />
    public BlockOutputs OutputsFor(JsonObject config) => _outputs;

    /// <inheritdoc />
    public async ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var name = ConfigValues.Text(context.Config["name"])?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            return SindriErrors.GraphBlockFailed.With("board_create needs a non-empty 'name'");
        }

        var repo = ConfigValues.Text(context.Config["repo"]);
        var projectKey = ConfigValues.Text(context.Config["projectKey"]);
        var columns = ReadColumns(context.Config["columns"]);
        if (columns.IsError)
        {
            return columns.Error;
        }

        var made = await boards.CreateBoard(
            new BoardToCreate(
                name,
                string.IsNullOrWhiteSpace(repo) ? null : repo.Trim(),
                string.IsNullOrWhiteSpace(projectKey) ? null : projectKey.Trim(),
                columns.Value),
            cancellationToken).ConfigureAwait(false);
        if (made.IsError)
        {
            return made.Error;
        }

        return new BlockResult(new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
        {
            ["boardId"] = made.Value.BoardId.Value,
            ["name"] = made.Value.Name,
            ["repo"] = made.Value.Repo,
            ["projectKey"] = made.Value.ProjectKey,
        });
    }

    private static Result<string[]?> ReadColumns(JsonNode? node)
    {
        if (node is null)
        {
            return Results.Success<string[]?>(value: null);
        }

        if (node is not JsonArray list || list.Any(static item => item?.GetValueKind() != JsonValueKind.String))
        {
            return SindriErrors.GraphBlockFailed.With("board_create 'columns' must be a list of text");
        }

        string[] columns = [.. list.Select(static item => item!.GetValue<string>())];   // why: every item was checked to be a JSON string
        return Results.Success<string[]?>(columns);
    }
}
