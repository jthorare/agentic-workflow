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
    public async ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var found = await pulls.Fetch(PrWaitBlock.LinkOf(ConfigValues.Text(context.Config["pull"]) ?? string.Empty), cancellationToken).ConfigureAwait(false);
        return found.IsError
            ? found.Error
            : new BlockResult(new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
            {
                ["pull"] = found.Value.Pull,
                ["repo"] = found.Value.Repo,
                ["head"] = found.Value.Head,
                ["base"] = found.Value.Base,
            });
    }
}
