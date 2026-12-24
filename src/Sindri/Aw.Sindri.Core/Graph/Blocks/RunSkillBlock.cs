using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Skills;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// The 'run_skill' block: one agent session per node run that runs a skill block (a skills/&lt;skill&gt;/block.yaml entry) in a fresh worktree on its own branch, inside the sandbox.
/// The seed is the skill's invocation alone; the skill writes its result file, and the node leaves by the outcome the block's 'outcomes' map names (and by 'out' whatever the outcome).
/// This class describes the block (config, outputs, checks against the loaded skill blocks); the walk runs it in the workflow's agent loop, as it runs 'run_agent'.
/// </summary>
/// <param name="skills">The skill blocks this process has now.</param>
public sealed class RunSkillBlock(ISkillBlocks skills) : IGraphBlock
{
    /// <summary>The fields every 'run_skill' node hands on besides the outputs its skill block declares.</summary>
    public static IReadOnlyDictionary<string, string> Standard { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["outcome"] = "string",
        ["status"] = "string",
        ["branch"] = "string",
        ["commit"] = "string",
        ["sessionId"] = "string?",
        ["usage"] = "object",
    };

    /// <inheritdoc />
    public string Type => "run_skill";

    /// <inheritdoc />
    public string Title => "Run skill";

    /// <inheritdoc />
    public BlockGroup Group => BlockGroup.AI;

    /// <inheritdoc />
    public bool IsTrigger => false;

    /// <inheritdoc />
    public BlockSchema Config { get; } = new(
    [
        new("skill", BlockFieldType.Text, Caption: "Skill block"),
        new("repo", BlockFieldType.Text, Caption: "Repository"),
        new("inputs", BlockFieldType.Map, Required: false, Caption: "What the skill gets"),
        new("timeout", BlockFieldType.Text, Caption: "Stop after (at most 48h)"),
        new("agent", BlockFieldType.Text, Required: false, Caption: "Agent", Choices: [new("claude-code", "Claude Code"), new("codex", "Codex"), new("antigravity", "Antigravity")]),
        new("reportVersion", BlockFieldType.Number, Required: false, Caption: "Accept done, blocked or waiting reports (1)", Advanced: true),
        new("connections", BlockFieldType.TextList, Required: false, Caption: "Connections it can use", Advanced: true),
    ]);

    /// <inheritdoc />
    public string Example => """{"skill":"review","repo":"web","inputs":{"pr":"{{trigger.number}}"},"timeout":"2h"}""";

    /// <summary>The loaded skill block a node names, or null.</summary>
    /// <param name="config">The node's config.</param>
    /// <returns>The block.</returns>
    public LoadedSkillBlock? Find(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return Text(config["skill"]) is { } id ? skills.Loaded.FirstOrDefault(b => string.Equals(b.Manifest.Name, id, StringComparison.Ordinal)) : null;
    }

    /// <summary>The outcome of an address-review node that made no commit: it leaves only by this, so what reviews on its default edge does not read the same head again.</summary>
    public const string NoChangeOutcome = "noChange";

    /// <summary>The outcome names a skill block can end with: the values of its 'outcomes' map and its success outcome, each once.</summary>
    /// <param name="block">The block's manifest entry.</param>
    /// <returns>The names.</returns>
    public static IReadOnlyList<string> Outcomes(SkillBlockManifest block)
    {
        ArgumentNullException.ThrowIfNull(block);
        string[] unchanged = string.Equals(block.Name, "address-review", StringComparison.Ordinal) ? [NoChangeOutcome] : [];
        return [.. new[] { block.Outcomes.Success }.Concat(block.Outcomes.Map.Values).Concat(unchanged).Distinct(StringComparer.Ordinal)];
    }

    /// <inheritdoc />
    public BlockOutputs OutputsFor(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        var block = Find(config);
        foreach (var (name, type) in Standard)
        {
            fields[name] = type;
        }

        // why: a block output wins over a standard field of the same name (bug-fix-orchestrator's 'branch' is the PR branch, not the node's worktree branch)
        foreach (var output in block?.Manifest.Outputs ?? [])
        {
            fields[output.Key] = "string?";   // why: an output is promised on the success outcome only; another outcome may leave it out (SkillResultReader)
        }

        return new BlockOutputs(fields, block is null ? null : ["out", .. Outcomes(block.Manifest).Where(static o => !string.Equals(o, "out", StringComparison.Ordinal))]);
    }

    /// <inheritdoc />
    public IReadOnlyList<(string Field, string Problem)> CheckConfig(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var problems = new List<(string Field, string Problem)>();
        if (Text(config["skill"]) is { } id && SkillProblem(id) is { } unknown)
        {
            problems.Add(("skill", unknown));
        }

        if (Find(config) is { } block)
        {
            problems.AddRange(InputProblems(block.Manifest, config["inputs"] as JsonObject ?? []).Select(static p => ("inputs", p)));
        }

        problems.AddRange(ValueProblems(config));
        return problems;
    }

    // The problems of the values that need no skill block: the timeout, the agent and the report version.
    private static IEnumerable<(string Field, string Problem)> ValueProblems(JsonObject config)
    {
        if (config["timeout"] is not null && RunSkillConfig.TimeoutProblem(config["timeout"]) is { } timeout)
        {
            yield return ("timeout", timeout);
        }

        if (Text(config["agent"]) is { } agent && !agent.Contains("{{", StringComparison.Ordinal) && !RunSkillConfig.Agents.Contains(agent, StringComparer.Ordinal))
        {
            yield return ("agent", $"is '{agent}'; use one of {string.Join(", ", RunSkillConfig.Agents)} (a skill's invocation is '/skill' for Claude Code and Antigravity, and '$skill' for Codex)");
        }

        if (config["reportVersion"] is { } version && !RunSkillConfig.IsReportVersion(version))
        {
            yield return ("reportVersion", $"must be {SkillReport.Version}, or leave it out");
        }
    }

    /// <inheritdoc />
    public BlockSummary Summarize(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return Text(config["skill"]) is { Length: > 0 } id ? new BlockSummary($"Run skill {id}") : new BlockSummary(Title);
    }

    /// <inheritdoc />
    public ValueTask<Result<BlockResult>> Execute(BlockContext context, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<BlockResult>>(SindriErrors.GraphBlockFailed.With("a run_skill node runs in the workflow's agent loop, not as a plain block"));

    // An id that is a reference can't be checked before the run, so it is refused: the inputs and outcomes come from the block the id names.
    private string? SkillProblem(string id)
    {
        if (id.Contains("{{", StringComparison.Ordinal))
        {
            return "can't be a reference: the inputs, outputs and outcomes come from the block it names; write a skill block id such as 'review'";
        }

        if (skills.Loaded.Any(b => string.Equals(b.Manifest.Name, id, StringComparison.Ordinal)))
        {
            return null;
        }

        var kebab = RunSkillConfig.Kebab(id);
        var named = skills.Loaded.Where(b => string.Equals(b.Skill, id, StringComparison.Ordinal)).Select(static b => b.Manifest.Name).ToList();
        if (named.Count == 0 && skills.Loaded.Any(b => string.Equals(b.Manifest.Name, kebab, StringComparison.Ordinal)))
        {
            named.Add(kebab);
        }

        if (named.Count > 0)
        {
            return $"is '{id}', which is not a skill block id; block ids are kebab-case: use '{string.Join("' or '", named)}'";
        }

        var skipped = skills.Skipped.FirstOrDefault(s => string.Equals(s.Name, id, StringComparison.Ordinal) || string.Equals(s.Name, kebab, StringComparison.Ordinal));
        if (skipped is not null)
        {
            return $"names skill block '{skipped.Name}', which did not load: {skipped.Reason} (fix the block.yaml, then check 'sindri skills')";
        }

        return skills.Loaded.Count == 0
            ? $"is '{id}', but no skill block is loaded from '{skills.Folder}' (fix: point AW_SINDRI_SKILLS_DIR at the toolkit's skills folder, or pass --skills <dir> to wf validate)"
            : $"is '{id}', which is no loaded skill block; use one of: {string.Join(", ", skills.Loaded.Select(static b => b.Manifest.Name).Order(StringComparer.Ordinal))}";
    }

    private static IEnumerable<string> InputProblems(SkillBlockManifest block, JsonObject inputs)
    {
        foreach (var input in block.Inputs.Where(i => i.Required && (Text(inputs[i.Key]) is not { } given || string.IsNullOrWhiteSpace(given))))
        {
            yield return $"has no '{input.Key}', which {block.Name} needs ({input.Label}); add it";
        }

        foreach (var problem in inputs.Select(p => InputProblem(block, p.Key, p.Value)).OfType<string>())
        {
            yield return problem;
        }
    }

    private static string? InputProblem(SkillBlockManifest block, string key, JsonNode? value)
    {
        var input = block.Inputs.FirstOrDefault(i => string.Equals(i.Key, key, StringComparison.Ordinal));
        if (input is null)
        {
            return $"'{key}' is not an input of {block.Name}; use {(block.Inputs.Count == 0 ? "none" : string.Join(", ", block.Inputs.Select(static i => i.Key)))}";
        }

        if (Text(value) is not { } text)
        {
            return $"'{key}' must be text (a reference such as '{{{{trigger.number}}}}' is text too)";
        }

        return input.Values is { } allowed && !text.Contains("{{", StringComparison.Ordinal) && !allowed.Contains(text, StringComparer.Ordinal)
            ? $"'{key}' is '{text}'; use one of {string.Join(", ", allowed)}"
            : null;
    }

    private static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
