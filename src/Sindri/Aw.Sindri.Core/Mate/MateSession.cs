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
}
