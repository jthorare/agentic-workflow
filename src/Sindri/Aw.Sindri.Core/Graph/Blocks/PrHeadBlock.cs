using System.Text.Json.Nodes;
using Aw.Kernel;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// The 'pr_head' block (issue 6774, F7): pins a pull request's newest head and fetches it into the profile's checkout of its repository. A later agent step reads that exact commit.
/// It changes no branch and writes nothing to the forge.
/// </summary>
/// <param name="pulls">Finds the checkout and fetches.</param>
public sealed class PrHeadBlock(IPullCheckoutPort pulls) : IGraphBlock
{
    /// <summary>The block's type name.</summary>
    public const string TypeName = "pr_head";

    private static readonly BlockOutputs _outputs = new(new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["pull"] = "string",
        ["repo"] = "string",
        ["head"] = "string",
        ["base"] = "string",
        ["title"] = "string",
        ["text"] = "string",
        ["files"] = "array",
        ["unlisted"] = "number",
        ["diff"] = "string",
        ["unread"] = "array",
        ["diffSize"] = "number",
        ["diffCap"] = "number",
    });

    /// <inheritdoc />
    public string Type => TypeName;

    /// <inheritdoc />
    public string Title => "Fetch a PR's head";

    /// <inheritdoc />
    public BlockGroup Group => BlockGroup.Data;

    /// <inheritdoc />
    public bool IsTrigger => false;

    /// <inheritdoc />
    public BlockSchema Config { get; } = new([new("pull", BlockFieldType.Text, Required: false, Caption: "Pull request")]);

    /// <inheritdoc />
    public string Example => """{"pull":"owner/name#42"}""";

    /// <inheritdoc />
    public BlockOutputs OutputsFor(JsonObject config) => _outputs;

    /// <inheritdoc />
    public IReadOnlyList<(string Field, string Problem)> CheckConfig(JsonObject config) => [];

    /// <inheritdoc />
    public async ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        // why: read here and not as a '{{...}}' in the config, which fails the step when the caller leaves the input out
        var named = ConfigValues.Text(context.Config["pull"]) ?? ConfigValues.Text(context.Resolve("trigger.payload.pull"));
        var found = await pulls.Fetch(string.IsNullOrWhiteSpace(named) ? null : PrWaitBlock.LinkOf(named), context.RunId, cancellationToken).ConfigureAwait(false);
        return found.IsError
            ? found.Error
            : new BlockResult(new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
            {
                ["pull"] = found.Value.Pull,
                ["repo"] = found.Value.Repo,
                ["head"] = found.Value.Head,
                ["base"] = found.Value.Base,
                ["title"] = found.Value.Title,
                ["text"] = found.Value.Text,
                ["files"] = new JsonArray([.. found.Value.Files.Select(static f => (JsonNode?)f)]),
                ["unlisted"] = found.Value.Unlisted,
                ["diff"] = found.Value.Diff,
                ["unread"] = new JsonArray([.. found.Value.Unread.Select(static f => (JsonNode?)f)]),
                ["diffSize"] = found.Value.DiffSize,
                ["diffCap"] = found.Value.DiffCap,
            });
    }
}
