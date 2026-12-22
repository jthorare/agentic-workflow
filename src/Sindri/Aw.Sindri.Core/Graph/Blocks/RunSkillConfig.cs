using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// A 'run_skill' node's config, read once: the skill block it runs (its kebab-case id from a skill's block.yaml), the repo the session works in, the block's inputs, the agent,
/// how long the node may take and the connections it names.
/// </summary>
/// <param name="Skill">The skill block's id ('review', 'bug-fix-orchestrator').</param>
/// <param name="Repo">The profile repo the session works in (a fresh worktree on its own branch).</param>
/// <param name="Inputs">The block's input values by key, interpolated.</param>
/// <param name="Agent">'claude-code', 'codex', 'antigravity' or 'agy', or null for the profile's agent.</param>
/// <param name="Timeout">How long the node may run (taken-over time excluded); at most <see cref="MaxTimeout"/>.</param>
/// <param name="Connections">The connections the node names; each one adds its sandbox host group.</param>
public sealed record RunSkillConfig(string Skill, string Repo, IReadOnlyDictionary<string, string> Inputs, string? Agent, TimeSpan Timeout, IReadOnlyList<string> Connections)
{
    /// <summary>The node's 'reportVersion' (1), or null: the result is read as before.</summary>
    public int? ReportVersion { get; init; }

    /// <summary>The longest a 'run_skill' node may run: a skill session that waits on the owner still ends, and its worktree is freed.</summary>
    public static TimeSpan MaxTimeout { get; } = TimeSpan.FromHours(48);

    /// <summary>The agents a node may name: those whose skill invocation form the seed knows ('/review 42' for Claude Code and Antigravity, '$review 42' for Codex).</summary>
    public static IReadOnlyList<string> Agents { get; } = ["claude-code", "codex", "antigravity", "agy"];

    /// <summary>Reads a node's interpolated config.</summary>
    /// <param name="config">The config, with every reference replaced.</param>
    /// <returns>The config, or why it can't be used.</returns>
    public static Result<RunSkillConfig> Parse(JsonObject config)
    {
        ArgumentNullException.ThrowIfNull(config);
        if (Text(config["skill"]) is not { Length: > 0 } skill)
        {
            return SindriErrors.GraphBlockFailed.With("run_skill needs a 'skill'");
        }

        if (Text(config["repo"]) is not { Length: > 0 } repo)
        {
            return SindriErrors.GraphBlockFailed.With("run_skill needs a 'repo'");
        }

        var agent = Text(config["agent"]);
        if (agent is not null && !Agents.Contains(agent, StringComparer.Ordinal))
        {
            return SindriErrors.GraphBlockFailed.With($"run_skill's 'agent' is '{agent}'; use one of {string.Join(", ", Agents)}");
        }

        if (TimeoutProblem(config["timeout"]) is { } problem)
        {
            return SindriErrors.GraphBlockFailed.With($"run_skill's 'timeout' {problem}");
        }

        var inputs = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in config["inputs"] as JsonObject ?? [])
        {
            if (Text(value) is not { } text)
            {
                return SindriErrors.GraphBlockFailed.With($"run_skill's input '{key}' is not text");
            }

            inputs[key] = text;
        }

        var timeout = RecipeDuration.From(Text(config["timeout"]) ?? string.Empty).Span;
        return new RunSkillConfig(skill, repo, inputs, NormalizeAgent(agent), timeout, Strings(config["connections"]));
    }

    private static string? NormalizeAgent(string? agent) => agent == "agy" ? "antigravity" : agent;

    /// <summary>What is wrong with a node's 'timeout', or null: it is required, written literally (a reference can't be bounded before the run), and at most <see cref="MaxTimeout"/>.</summary>
    /// <param name="node">The 'timeout' value as written.</param>
    /// <returns>The problem, or null.</returns>
    public static string? TimeoutProblem(JsonNode? node)
    {
        if (Text(node) is not { } text)
        {
            return "is required; write a whole number and m, h or d, at most 48h, such as '2h'";
        }

        if (text.Contains("{{", StringComparison.Ordinal))
        {
            return "can't be a reference: the bound must be known before the run; write a whole number and m, h or d, such as '2h'";
        }

        if (!RecipeDuration.TryFrom(text, out var duration))
        {
            return $"is '{text}'; write a whole number and m, h or d, such as '2h'";
        }

        return duration.Span > MaxTimeout ? $"is '{text}', longer than 48h, the most a run_skill node may run; lower it or split the work" : null;
    }

    /// <summary>The kebab-case form of a name ('officeHours' is 'office-hours'): a skill block id is kebab-case while its skill's folder is camelCase.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The kebab-case form.</returns>
    public static string Kebab(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var text = new System.Text.StringBuilder(name.Length + 4);
        foreach (var c in name)
        {
            if (char.IsAsciiLetterUpper(c))
            {
                _ = text.Length > 0 ? text.Append('-') : text;
                _ = text.Append(char.ToLowerInvariant(c));
            }
            else
            {
                _ = text.Append(c == '_' ? '-' : c);
            }
        }

        return text.ToString();
    }

    private static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static IReadOnlyList<string> Strings(JsonNode? node) => node is JsonArray list ? [.. list.Select(Text).OfType<string>()] : [];
}
