using Aw.Kernel;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Profile;

/// <summary>Which agents this computer may use: the profile's 'workflow.agent.use', agent names with commas between them (L21). An agent outside the list counts as not installed; without the key every agent counts.</summary>
public static class AgentUse
{
    /// <summary>The key's path in the profile.</summary>
    public const string Key = "workflow.agent.use";

    /// <summary>Why an agent outside the list can't start, after 'is'.</summary>
    public const string Outside = "not in " + Key;

    /// <summary>The names in the key's text, in the order written.</summary>
    /// <param name="use">The key's text, or null without the key.</param>
    /// <returns>The names; null without the key.</returns>
    public static IReadOnlyList<string>? Names(string? use) => use?.Split(',', StringSplitOptions.TrimEntries);

    /// <summary>Whether this computer may use <paramref name="agent"/>.</summary>
    /// <param name="profile">The live profile, or null when there is none.</param>
    /// <param name="agent">The agent.</param>
    /// <returns>True when it is in the list or there is no list.</returns>
    public static bool Allows(SindriProfile? profile, AgentId agent) =>
        Names(profile?.Workflow?.Agent?.Use) is not { } names || names.Contains(agent.Value, StringComparer.Ordinal);

    /// <summary>Why <paramref name="agent"/> can't start on this computer.</summary>
    /// <param name="profile">The live profile, or null when there is none.</param>
    /// <param name="agent">The agent.</param>
    /// <returns>SND-LAUNCH-003 naming the key and the fix, or null when the agent is allowed.</returns>
    public static Error? Refusal(SindriProfile? profile, AgentId agent) =>
        Allows(profile, agent)
            ? null
            : SindriErrors.LaunchAgentMissing.With($"this computer may not use {AgentOrder.Name(agent)}: {Key} is '{profile?.Workflow?.Agent?.Use}' (fix: add {agent.Value} to {Key}, or pick another agent)");
}
