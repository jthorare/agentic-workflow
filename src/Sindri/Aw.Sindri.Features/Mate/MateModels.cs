using System.Globalization;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Mate;

/// <summary>The model each agent is the Mate on when nobody named one (issue 5696): the agy default, Claude Opus, Codex Astra. No id is written here: the agent's own list has it.</summary>
internal static class MateModels
{
    internal const string Antigravity = "antigravity";
    internal const string Claude = "claude-code";
    internal const string Codex = "codex";

    // the efforts the flags of both take; every other value could end the agent at its start
    private static readonly string[] _claudeEfforts = ["low", "medium", "high", "xhigh", "max"];
    private static readonly string[] _codexEfforts = ["low", "medium", "high"];

    // high first, then a model without a strength, then the weaker ones; the ones above high only when nothing else is there
    private static readonly string[] _strengths = ["high", string.Empty, "medium", "low", "xhigh", "max"];

    /// <summary>The model of the agent's family.</summary>
    /// <param name="agent">The agent.</param>
    /// <param name="listed">Its models.</param>
    /// <returns>The id for the model flag; null for the agent's own default, when it lists none of its family.</returns>
    internal static string? Of(AgentId agent, IReadOnlyList<ModelFacts> listed) => agent.Value switch
    {
        Claude => "opus",   // Claude Code turns the name into its newest Opus itself
        Codex => Best(listed, "astra"),
        _ => null,
    };

    /// <summary>The model and the effort a start gets for an effort a person named. An Antigravity model has its strength in its id.</summary>
    /// <param name="agent">The agent.</param>
    /// <param name="model">The model, or null for the agent's default.</param>
    /// <param name="effort">The effort.</param>
    /// <param name="listed">The agent's models.</param>
    /// <returns>What to start on; null when the agent has no such effort for that model.</returns>
    internal static (string? Model, string? Effort)? WithEffort(AgentId agent, string? model, string effort, IReadOnlyList<ModelFacts> listed)
    {
        if (string.Equals(agent.Value, Antigravity, StringComparison.Ordinal))
        {
            model ??= Best(listed, "neon");
            var wanted = model is null ? null : $"{Base(model)}-{effort}";
            return listed.Any(m => string.Equals(m.Slug, wanted, StringComparison.Ordinal)) ? (wanted, null) : null;
        }

        var known = agent.Value switch { Claude => _claudeEfforts, Codex => _codexEfforts, _ => [] };
        return known.Contains(effort, StringComparer.Ordinal) ? (model, effort) : null;
    }

    private static string? Best(IReadOnlyList<ModelFacts> listed, string family) => listed
        .Select(static m => m.Slug)
        .Where(slug => Words(slug) is var words && words.Contains(family, StringComparer.OrdinalIgnoreCase) && !words.Contains("orchestrator", StringComparer.OrdinalIgnoreCase))
        .OrderByDescending(Version)
        .ThenBy(static slug => Array.IndexOf(_strengths, Strength(slug)))
        .FirstOrDefault();

    private static string[] Words(string slug) => slug.Split('-', StringSplitOptions.RemoveEmptyEntries);

    private static (int Major, int Minor) Version(string slug) =>
        Words(slug).Select(ParseVersion).FirstOrDefault(static v => v.Major > 0 || v.Minor > 0);

    private static (int Major, int Minor) ParseVersion(string word)
    {
        var parts = word.Split('.');
        if (parts.Length is < 1 or > 2 || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var major))
        {
            return default;
        }

        var minor = parts.Length == 2 ? (int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : -1) : 0;
        return minor < 0 ? default : (major, minor);
    }

    private static string Strength(string slug) => Words(slug) is [_, .., var last] && _strengths.Contains(last, StringComparer.Ordinal) ? last : string.Empty;

    private static string Base(string slug) => Strength(slug) is { Length: > 0 } strength ? slug[..^(strength.Length + 1)] : slug;
}
