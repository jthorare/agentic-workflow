namespace Aw.Sindri.Core.Mate;

/// <summary>The fixed names of the Centralized Mate (Boards D2, PR 8): one persistent, repo-less agent session across every board.</summary>
public static class MateSession
{
    /// <summary>The Mate's tmux session name on this home's own tmux server (the server's name carries the home, issue 5792).</summary>
    public const string Name = "snd-mate";

    /// <summary>The Mate's Rex session label for the default home; another home adds a hash of its path (issue 5954).</summary>
    public const string RexLabel = "sindri-mate";

    /// <summary>The Mate's MCP route: the only path the Mate forwarder passes, and the only route the Mate launch secret opens.</summary>
    public const string McpPath = "/sindri/mate/mcp";

    /// <summary>The Mate's working folder under the Sindri home: it holds no repo, only the MCP config the launcher writes.</summary>
    public const string FolderName = "mate";

    /// <summary>Sindri's own first message to a new Mate; a chat doesn't show it.</summary>
    public const string WatchTask = "Start the Sindri event watch now, as your instructions describe.";

    /// <summary>The first task of a Mate that watches for events and resumes its conversation (issue 5966): the watch ended with the agent that ran it. A chat doesn't show it.</summary>
    public const string WatchAgainTask = "Sindri restarted and resumed this conversation. Start the Sindri event watch again, as your instructions describe.";

    /// <summary>The file in the Mate's folder that tells a new agent what was said before it (issue 5696).</summary>
    public const string HandoffFile = "handoff.md";

    /// <summary>The first task of an agent that takes over from another one (issue 5696). What was said stands in the file, never on the command line. A chat doesn't show it.</summary>
    public const string HandoffTask = "You go on as the Mate in place of another agent. Read " + HandoffFile + " in this folder now: it holds what was said before, and the owner's message that still waits for an answer, if there is one. Answer that message. When none waits, say in one line that you have taken over.";

    /// <summary>Whether <paramref name="text"/> is a first task that Sindri gave the Mate, which no chat shows.</summary>
    /// <param name="text">A line of the conversation.</param>
    /// <returns>True when Sindri wrote it.</returns>
    public static bool IsTask(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return string.Equals(text, WatchTask, StringComparison.Ordinal) || string.Equals(text, WatchAgainTask, StringComparison.Ordinal) || text.StartsWith(HandoffTask, StringComparison.Ordinal);
    }
}
