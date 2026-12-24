using Aw.Kernel;
using Aw.Meta.Core.Lanes;

namespace Aw.Meta.Core.Ports;

/// <summary>A lane's tmux session: what runs in it, who is attached, and the one wake line.</summary>
public interface ILanePane
{
    /// <summary>Looks at the session.</summary>
    /// <param name="session">The session name ("team-lane"); targeted exactly.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The pane's state, or null when there is no such session (or tmux is not available).</returns>
    public ValueTask<Result<PaneState?>> Probe(string session, CancellationToken cancellationToken);

    /// <summary>Reads the pid of the process the session's pane started (tmux's pane_pid).</summary>
    /// <param name="session">The session name ("team-lane"); targeted exactly.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The pid, null when there is no such session, or an error when tmux can't be asked or doesn't answer in time.</returns>
    public ValueTask<Result<int?>> PanePid(string session, CancellationToken cancellationToken);

    /// <summary>Reads the session's pane width in columns (tmux's pane_width).</summary>
    /// <param name="session">The session name ("team-lane"); targeted exactly.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The width, or null when there is no such session (or tmux is not available).</returns>
    public ValueTask<Result<int?>> Width(string session, CancellationToken cancellationToken);

    /// <summary>The tmux socket name the adapter runs on (-L), for the commands an error tells a person to run.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The name, or null when there is none (no team config).</returns>
    public ValueTask<Result<string?>> Socket(CancellationToken cancellationToken);

    /// <summary>Types text into the session's pane without pressing Enter: literal mode, exact target.</summary>
    /// <param name="session">The session name.</param>
    /// <param name="text">The text, sent literally.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success, or the failure to run tmux.</returns>
    public ValueTask<Result<Unit>> Type(string session, string text, CancellationToken cancellationToken);

    /// <summary>Presses Enter in the session's pane.</summary>
    /// <param name="session">The session name.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success, or the failure to run tmux.</returns>
    public ValueTask<Result<Unit>> PressEnter(string session, CancellationToken cancellationToken);

    /// <summary>Presses Escape in the session's pane: dismisses a menu Claude Code shows (the usage-limit menu), cancels nothing in the input box.</summary>
    /// <param name="session">The session name.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success, or the failure to run tmux.</returns>
    public ValueTask<Result<Unit>> PressEscape(string session, CancellationToken cancellationToken);

    /// <summary>Clears the row of the session's input box that the cursor is on, and moves to the row above (Ctrl+U, then Backspace), so typed text that must not be submitted doesn't sit there for the next send (#3521). A box with more rows needs one call per row (#5410).</summary>
    /// <param name="session">The session name.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success, or the failure to run tmux.</returns>
    public ValueTask<Result<Unit>> ClearInput(string session, CancellationToken cancellationToken);

    /// <summary>Reads what the session's pane shows now, as plain text: no styles and no escape sequences. Text Claude only suggests in an empty input box (dim, less a first letter under a drawn cursor: a suggested prompt, the placeholder) is left out, so a box nobody typed in reads empty (#5440).</summary>
    /// <param name="session">The session name.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The visible text, or the failure to run tmux.</returns>
    public ValueTask<Result<string>> Capture(string session, CancellationToken cancellationToken);

    /// <summary>Types one line into the session's pane and presses Enter: literal mode, exact target.</summary>
    /// <param name="session">The session name.</param>
    /// <param name="line">The line, sent literally.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success, or the failure to run tmux.</returns>
    public ValueTask<Result<Unit>> Wake(string session, string line, CancellationToken cancellationToken);
}
