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
}
