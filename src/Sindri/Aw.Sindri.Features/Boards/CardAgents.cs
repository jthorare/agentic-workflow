using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Features.Boards;

/// <summary>Which agent a card gets for a new conversation (issue 6916): the one a person chose, else Claude Code.</summary>
internal static class CardAgents
{
    internal const string Claude = "claude-code";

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
        var note = $"This {Name(agent)} agent has ended. It comes back only when you press Resume or Start. Sindri types nothing into it, so write your message in its terminal then, or take the message back.";
        return new CardResumeHold(SindriErrors.WakeAgentUnreachable.With(note), note);
    }

    /// <summary>What brings the agent back once the person has put right what stopped it.</summary>
    internal static string Then(string agent) => ComesBackUnasked(agent) ? "the agent comes back by itself" : "press Resume again";

    internal static string Name(string agent) => agent switch
    {
        Claude => "Claude Code",
        "codex" => "Codex",
        "cursor" => "Cursor",
        "antigravity" => "Antigravity",
        _ => agent,
    };
}
