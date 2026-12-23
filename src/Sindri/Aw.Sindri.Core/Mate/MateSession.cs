namespace Aw.Sindri.Core.Mate;

/// <summary>The fixed names of the Centralized Mate (Boards D2, PR 8): one persistent, repo-less agent session across every board.</summary>
public static class MateSession
{
    /// <summary>The Mate's tmux session name on Sindri's own tmux server.</summary>
    public const string Name = "snd-mate";

    /// <summary>The Mate's Rex session label when Rex is running.</summary>
    public const string RexLabel = "sindri-mate";

    /// <summary>The Mate's MCP route: the only path the Mate forwarder passes, and the only route the Mate launch secret opens.</summary>
    public const string McpPath = "/sindri/mate/mcp";

    /// <summary>The Mate's working folder under the Sindri home: it holds no repo, only the MCP config the launcher writes.</summary>
    public const string FolderName = "mate";

    /// <summary>Sindri's own first message to a new Mate; a chat doesn't show it.</summary>
    public const string WatchTask = "Start the Sindri event watch now, as your instructions describe.";
}
