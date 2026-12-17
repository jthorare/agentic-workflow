using System.Text.Json.Nodes;
using Aw.Kernel;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// The 'meta_gate_run' block (D12): hands a pull request's local gate to the aw-meta team that gates the repo, through <see cref="IMetaGatePort"/>.
/// 'check' runs merge-check, 'gate' gate-run (flaky tests rerun there), 'merge' merge-run. It leaves by 'passed', 'failed' or 'no_team';
/// a repo no team gates leaves by 'no_team', so the workflow goes on with the repo's usual checks.
/// </summary>
public sealed class MetaGateRunBlock(IMetaGatePort gates) : IGraphBlock
{
    /// <summary>The block's type name.</summary>
    public const string TypeName = "meta_gate_run";

    /// <summary>The branch of a passed check, gate or merge.</summary>
    public const string PassedBranch = "passed";

    /// <summary>The branch of a failed check, a red gate or a refused merge.</summary>
    public const string FailedBranch = "failed";

    /// <summary>The branch taken when no aw-meta team gates the repo.</summary>
    public const string NoTeamBranch = "no_team";

    private static readonly BlockOutputs _outputs = new(
        new Dictionary<string, string>(StringComparer.Ordinal) { ["outcome"] = "string", ["team"] = "string?", ["detail"] = "string", ["checks"] = "array", ["sha"] = "string?" },
        [PassedBranch, FailedBranch, NoTeamBranch]);

    /// <inheritdoc />
    public string Type => TypeName;

    /// <inheritdoc />
    public string Title => "Run the team's gate";

    /// <inheritdoc />
    public BlockGroup Group => BlockGroup.Outputs;

    /// <inheritdoc />
    public bool IsTrigger => false;

    /// <inheritdoc />
    public BlockSchema Config { get; } = new([
        new("repo", BlockFieldType.Text, Caption: "Repository"),
        new("pr", BlockFieldType.Number, Caption: "Pull request"),
        new("action", BlockFieldType.Text, Caption: "What to run", Choices: [new("check", "Check the merge order"), new("gate", "Run the gate"), new("merge", "Merge")]),
        new("team", BlockFieldType.Text, Required: false, Caption: "Team", Advanced: true),
    ]);

    /// <inheritdoc />
    public string Example => """{"repo":"web","pr":"{{trigger.pr}}","action":"gate"}""";

    /// <inheritdoc />
    public BlockOutputs OutputsFor(JsonObject config) => _outputs;

    /// <inheritdoc />
    public IReadOnlyList<(string Field, string Problem)> CheckConfig(JsonObject config) => throw new NotSupportedException("red: meta_gate_run is not built yet");

    /// <summary>Whether a node's config may merge: its 'action' is 'merge', or anything but a literal 'check' or 'gate' (fail closed).</summary>
    /// <param name="config">The node's config as written.</param>
    /// <returns>True when a run of the node may run merge-run.</returns>
    public static bool MayMerge(JsonObject config) => throw new NotSupportedException($"red: meta_gate_run is not built yet ({config})");

    /// <inheritdoc />
    public ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken) => throw new NotSupportedException($"red: meta_gate_run is not built yet ({gates})");
}
