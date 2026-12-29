using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Features.Boards;

/// <summary>Which agent a card gets for a new conversation (issue 6916): the one a person chose, else Claude Code.</summary>
internal static class CardAgents
{
    internal const string Claude = "claude-code";

    private const string Codex = "codex";

    private const string Antigravity = "antigravity";

    /// <summary>The agents that can run a column's skill (issue 6782).</summary>
    internal static IReadOnlyList<string> WithSkills { get; } = [Claude, Codex, Antigravity];

    internal static string Of(BoardCardRow card) => card.Agent ?? Claude;

    /// <summary>
    /// Whether the agent gets messages only in its terminal (issue 6916): another agent than Claude Code that reports no turn end may sit at a question, and the
    /// Enter after a message would answer it. Claude Code keeps the rule of 'has started' (issue 6774), also one that ran before an update.
    /// </summary>
    /// <param name="reportsTurnEnds">Whether the launch reports the end of a turn.</param>
    /// <param name="agent">The launch's agent, or null when no launch is known.</param>
    internal static bool OnlyInTerminal(bool reportsTurnEnds, string? agent) => !reportsTurnEnds && agent is not null && !string.Equals(agent, Claude, StringComparison.Ordinal);

    /// <summary>
    /// Whether an ended conversation of the agent comes back without a person's press (issue 6916). Only Claude Code: another agent reports no turn end yet,
    /// and the id it saved can miss, so a message, a red check, a timer or an agent's wake is kept and starts nothing.
    /// </summary>
    internal static bool ComesBackUnasked(string agent) => string.Equals(agent, Claude, StringComparison.Ordinal);

    /// <summary>What holds back an agent that does not come back unasked.</summary>
    internal static CardResumeHold OnlyByPress(string agent)
    {
        var note = $"This {Name(agent)} agent has ended. It comes back only when you press Resume or Start; your message waits.";
        return new CardResumeHold(SindriErrors.WakeAgentUnreachable.With(note), note);
    }

    /// <summary>A skill's name in the form that runs it as the start of a message.</summary>
    /// <remarks>Codex names a skill with '$', and '/' is for its own commands. Claude Code and Antigravity run '/name'. A run_skill step uses the same forms.</remarks>
    internal static string Typed(string agent, string skill) => (string.Equals(agent, Codex, StringComparison.Ordinal) ? "$" : "/") + skill;

    internal static string Name(string agent) => agent switch
    {
        Claude => "Claude Code",
        Codex => "Codex",
        "cursor" => "Cursor",
        Antigravity => "Antigravity",
        _ => agent,
    };
}
