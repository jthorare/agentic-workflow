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

    internal static string Name(string agent) => agent switch
    {
        Claude => "Claude Code",
        "codex" => "Codex",
        "cursor" => "Cursor",
        "antigravity" => "Antigravity",
        _ => agent,
    };
}
