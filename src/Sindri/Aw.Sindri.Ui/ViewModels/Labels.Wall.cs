using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): the Work page's Live Wall with no pane (issue 6531).</summary>
internal static partial class Labels
{
    /// <summary>The heading with no agent session running.</summary>
    internal const string WallEmptyTitle = "No live agent panes yet";

    /// <summary>The advice with no agent session running.</summary>
    internal const string WallEmptyText = "Start Claude Code, Antigravity, Codex, or a tmux session to see live panes here.";

    /// <summary>The advice when sessions run and the picked board holds none of them.</summary>
    internal const string WallElsewhereText = "A repo board with no Linear project shows the sessions in its repo. Other boards show the sessions linked to an open card. "
        + "Pick another board. An agent that Sindri started, or one in Rex, can also join this one: ask it to run sindri session bind "
        + "with the issue or PR of a card here. In Rex it adds --rex-block \"$REX_BLOCK\".";

    /// <summary>The body of a pane whose session runs outside tmux and Rex.</summary>
    /// <param name="host">Where the session runs, as served.</param>
    /// <returns>The sentence.</returns>
    internal static string WallNoOutput(string host) =>
        host + ": Sindri can't show this session's output. It shows sessions that run in tmux or Rex, so start the agent in one of those to watch it here.";

    /// <summary>The host of a session whose host Sindri could not tell.</summary>
    internal const string WallUnknownHost = "Unknown terminal";

    /// <summary>The body of a pane with no live output, by the kind of its host.</summary>
    /// <param name="kind">The host's kind, as served.</param>
    /// <param name="host">Where the session runs.</param>
    /// <returns>The sentence.</returns>
    internal static string WallNoOutput(string kind, string host) => WallNoOutput(host);

    /// <summary>The heading when sessions run and the picked board holds none of them.</summary>
    /// <param name="running">The live sessions, at least one.</param>
    /// <returns>The heading.</returns>
    internal static string WallElsewhereTitle(int running) => running == 1
        ? "1 agent session is running, but not on this board"
        : string.Create(CultureInfo.InvariantCulture, $"{running} agent sessions are running, but none on this board");
}
