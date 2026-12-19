namespace Aw.RemoteLink.Core;

/// <summary>
/// The commands the phone runs on the computer, as fixed strings. <c>sindri</c> is looked up on the ssh PATH and then in <c>$HOME/.local/bin</c>;
/// a computer that has none makes the command exit 127. Nothing typed by the person or read from the computer is ever put into one.
/// </summary>
public static class SindriCommands
{
    private const string Locate = "PATH=\"$PATH:$HOME/.local/bin\"; command -v sindri >/dev/null 2>&1 || exit 127; ";

    // Detached so the ssh exec returns: no stdin, stdout and stderr to /dev/null, in the background.
    private const string StartLinux = "nohup sindri --headless </dev/null >/dev/null 2>&1 &";

    // To be proven on a real Mac: a Sindri started through ssh sits outside the person's login session and may not reach the login keychain,
    // where Claude Code keeps its sign-in. 'launchctl asuser' runs the start inside that session. The plan also names 'gui/<uid>'.
    private const string StartMacToBeProvenOnARealMac =
        "launchctl asuser \"$(id -u)\" /bin/sh -c 'PATH=\"$PATH:$HOME/.local/bin\"; nohup sindri --headless </dev/null >/dev/null 2>&1 &'";

    /// <summary>Gets the command that prints Sindri's remote status as JSON. It exits 1 with JSON when Sindri isn't running and 127 with no <c>sindri</c>.</summary>
    public static string Status { get; } = Locate + "sindri remote status --json";

    /// <summary>Gets the command that makes a one-time pair code and prints it as JSON. It exits 2 with an <c>SND-REMOTE-004</c> line when remote access is off.</summary>
    public static string Pair { get; } = Locate + "sindri remote pair --json";

    /// <summary>Gets the command that starts Sindri detached; Linux and macOS are told apart by <c>uname -s</c> on the computer.</summary>
    public static string Start { get; } =
        Locate + "if [ \"$(uname -s)\" = Darwin ]; then " + StartMacToBeProvenOnARealMac + "; else " + StartLinux + "; fi";
}
