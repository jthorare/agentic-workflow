using System.Globalization;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Mate;

/// <summary>The lines that say who the Mate is now and why (issue 5696).</summary>
internal static class MateWords
{
    private const string Waits = "The Mate waits: ";

    /// <summary>The human-readable name of an agent id.</summary>
    internal static string AgentName(string agent) => agent switch
    {
        MateModels.Claude => "Claude Code",
        MateModels.Codex => "Codex",
        "cursor" => "Cursor",
        MateModels.Antigravity => "Antigravity",
        _ => agent,
    };

    /// <summary>' until ...' in this computer's time, or nothing when nobody knows.</summary>
    internal static string Until(DateTimeOffset? until, TimeProvider clock) => until is { } at
        ? " until " + TimeZoneInfo.ConvertTime(at, clock.LocalTimeZone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
        : string.Empty;

    /// <summary>What a Mate at its limit says while nobody goes on for it.</summary>
    /// <param name="agent">The agent that is out of usage.</param>
    /// <param name="when">When it has usage again, starting with a space; empty when nobody knows.</param>
    /// <param name="maySwitch">Whether the profile lets Sindri change the agent.</param>
    internal static string Waiting(AgentId agent, string when, bool maySwitch) =>
        $"{Waits}{AgentName(agent.Value)} is out of usage{(when.Length > 0 ? when : "; Sindri doesn't know until when")}. "
        + (maySwitch ? "No other agent can go on now." : "The profile keeps Sindri from changing the agent (workflow.agent.switchOnLimit: off).");

    internal static bool IsWaiting(string? note) => note?.StartsWith(Waits, StringComparison.Ordinal) == true;

    internal static string AfterLimit(AgentId now, AgentId before, string when) => $"{AgentName(now.Value)} answers now, because {AgentName(before.Value)} is out of usage{when}.";

    internal static string Asked(AgentId now) => $"{AgentName(now.Value)} answers now, because you asked for it.";

    internal static string Coming(AgentId next) => $"{AgentName(next.Value)} goes on as the Mate when the running answer ends.";

    internal static string NotStarted(AgentId next, string reason, AgentId goesOn) => $"{AgentName(next.Value)} could not start: {reason}. {AgentName(goesOn.Value)} goes on.";
}
