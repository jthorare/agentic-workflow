using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Home;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// The 'meta_gate_run' block (D12): hands a pull request's local gate to the aw-meta team that gates the repo, through <see cref="IMetaGatePort"/>.
/// 'check' runs merge-check, 'gate' gate-run (flaky tests rerun there), 'merge' merge-run. It leaves by 'passed', 'failed' or 'no_team';
/// a repo no team gates leaves by 'no_team', so the workflow goes on with the repo's usual checks. A red gate is a branch, not a failed node;
/// the node fails only when aw-meta can't answer. 'action' is one literal word, so a start can tell a merge before it runs (<see cref="RunSkillStartGuard"/>).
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

    private static readonly Dictionary<string, MetaGateAction> _actions = new(StringComparer.Ordinal)
    {
        ["check"] = MetaGateAction.Check,
        ["gate"] = MetaGateAction.Gate,
        ["merge"] = MetaGateAction.Merge,
    };

    /// <inheritdoc />
    public string Type => TypeName;

    /// <inheritdoc />
    public string Title => "Run the team's gate";

    /// <inheritdoc />
    public BlockGroup Group => BlockGroup.Outputs;

    /// <inheritdoc />
    public string Effect => GraphEffect.Checked;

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
    public string Example => """{"repo":"web","pr":42,"action":"gate"}""";

    /// <inheritdoc />
    public BlockOutputs OutputsFor(JsonObject config) => _outputs;

    /// <inheritdoc />
    public IReadOnlyList<(string Field, string Problem)> CheckConfig(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return config["action"] is JsonValue value && value.TryGetValue<string>(out var word) && !_actions.ContainsKey(word)
            ? [("action", ActionProblem(word))]
            : [];
    }

    /// <summary>Whether a node's config may merge: its 'action' is 'merge', or anything but a literal 'check' or 'gate' (fail closed).</summary>
    /// <param name="config">The node's config as written.</param>
    /// <returns>True when a run of the node may run merge-run.</returns>
    public static bool MayMerge(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return !(config["action"] is JsonValue value && value.TryGetValue<string>(out var word) && _actions.TryGetValue(word, out var action) && action != MetaGateAction.Merge);
    }

    /// <inheritdoc />
    public async ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var ask = Read(context);
        if (ask.IsError)
        {
            return ask.Error;
        }

        var verdict = await gates.Run(ask.Value, cancellationToken).ConfigureAwait(false);
        return verdict.IsError ? verdict.Error : Leave(verdict.Value);
    }

    private static Result<MetaGateAsk> Read(BlockContext context)
    {
        if (ConfigValues.Text(context.Config["repo"])?.Trim() is not { Length: > 0 } repo)
        {
            return Failed("meta_gate_run needs a 'repo': the profile repo's name");
        }

        if (Pr(context.Config["pr"]) is not { } pr)
        {
            return Failed("meta_gate_run's 'pr' must be a pull request number above 0 (such as 42, or '#42' from a reference)");
        }

        var word = ConfigValues.Text(context.Config["action"]) ?? string.Empty;
        if (!_actions.TryGetValue(word, out var action))
        {
            return Failed("meta_gate_run's 'action' " + ActionProblem(word));
        }

        var team = ConfigValues.Text(context.Config["team"])?.Trim() is { Length: > 0 } named ? named : null;
        return MetaQueryRules.TeamProblem(team) is { } problem
            ? Failed($"meta_gate_run's 'team': {problem}")
            : new MetaGateAsk(context.RunId, repo, pr, action, team);
    }

    private static int? Pr(JsonNode? node)
    {
        var number = ConfigValues.Int(node) ?? (ConfigValues.Text(node)?.Trim() is { Length: > 1 } text && text[0] == '#'
            && int.TryParse(text.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : null);
        return number is > 0 ? number : null;
    }

    private static string ActionProblem(string word) =>
        $"is '{word}'; write one of check, gate or merge as a literal word (a reference can't be checked before the run)";

    private static BlockResult Leave(MetaGateVerdict verdict)
    {
        var (outcome, branch) = verdict.Outcome switch
        {
            MetaGateOutcome.Passed => ("passed", PassedBranch),
            MetaGateOutcome.Failed => ("failed", FailedBranch),
            MetaGateOutcome.NoTeam => ("no_team", NoTeamBranch),
            _ => throw new ArgumentOutOfRangeException(nameof(verdict), verdict.Outcome, "an outcome this block does not know"),
        };
        var outputs = new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
        {
            ["outcome"] = outcome,
            ["detail"] = verdict.Detail,
            ["checks"] = new JsonArray([.. verdict.Checks.Select(static c => (JsonNode)new JsonObject { ["name"] = c.Name, ["ok"] = c.Ok, ["detail"] = c.Detail })]),
        };
        if (verdict.Team is { } team)
        {
            outputs["team"] = team;
        }

        if (verdict.Sha is { } sha)
        {
            outputs["sha"] = sha;
        }

        return new BlockResult(outputs, [branch]);
    }

    private static Result<MetaGateAsk> Failed(string message) => SindriErrors.GraphBlockFailed.With(message);
}
