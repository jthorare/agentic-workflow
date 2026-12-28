namespace Aw.RemoteLink.Core;

/// <summary>
/// The commands the phone runs on the computer, as fixed strings. The 'sindri' program is looked up in three places, in this order: 'sindri' on
/// the ssh PATH, '$HOME/.local/bin/sindri', then '$HOME/.agentic-workflow/bin/cs/current/sindri'. A computer that has none makes the command
/// exit 127. Status, pair and start share the one lookup snippet. Nothing typed by the person or read from the computer is ever put into one.
/// </summary>
public static class SindriCommands
{
    // Sets $S to the first of the three that is an executable; exits 127 when none is.
    private const string Locate =
        "S=; for c in sindri \"$HOME/.local/bin/sindri\" \"$HOME/.agentic-workflow/bin/cs/current/sindri\"; do " +
        "case \"$c\" in */*) [ -f \"$c\" ] && [ -x \"$c\" ];; *) command -v \"$c\" >/dev/null 2>&1;; esac && { S=\"$c\"; break; }; done; [ -n \"$S\" ] || exit 127; ";

    // Detached so the ssh exec returns: no stdin, stdout and stderr to /dev/null, in the background. 'setsid' (when there is one) starts a new session, so
    // closing the ssh session sends no hangup to it. Whether Sindri also survives the person logging out of that box without 'loginctl enable-linger' is to be
    // proven on a real box; this code does not claim it.
    private const string StartLinux =
        "if command -v setsid >/dev/null 2>&1; then setsid nohup \"$S\" --headless >/dev/null 2>&1 </dev/null & " +
        "else nohup \"$S\" --headless >/dev/null 2>&1 </dev/null & fi";

    // To be proven on a real Mac: a Sindri started through ssh sits outside the person's login session and may not reach the login keychain,
    // where Claude Code keeps its sign-in. 'launchctl asuser' runs the start inside that session. The sindri path goes in as an argument (positional parameter), never pasted into the inner string, so a quote or a space in $HOME can't break it. The plan also names 'gui/<uid>'.
    private const string StartMacToBeProvenOnARealMac =
        "launchctl asuser \"$(id -u)\" /bin/sh -c 'nohup \"$1\" --headless </dev/null >/dev/null 2>&1 &' sh \"$S\"";

    /// <summary>Gets the command that prints Sindri's remote status as JSON. It exits 1 with JSON when Sindri isn't running and 127 with no 'sindri'.</summary>
    public static string Status { get; } = Locate + "\"$S\" remote status --json";

    /// <summary>Gets the command that makes a one-time pair code and prints it as JSON. It exits 2 with an 'SND-REMOTE-004' line when remote access is off.</summary>
    public static string Pair { get; } = Locate + "\"$S\" remote pair --json";

    /// <summary>Gets the command that starts Sindri detached; Linux and macOS are told apart by 'uname -s' on the computer.</summary>
    public static string Start { get; } =
        Locate + "if [ \"$(uname -s)\" = Darwin ]; then " + StartMacToBeProvenOnARealMac + "; else " + StartLinux + "; fi";
}
