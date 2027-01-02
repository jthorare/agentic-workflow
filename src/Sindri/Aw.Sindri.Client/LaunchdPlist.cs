using System.Security;
using System.Text;

namespace Aw.Sindri.Client;

/// <summary>
/// The LaunchAgent that keeps 'sindri serve' running for the logged-in user on macOS (boards PR 13): started at login, started again when it crashes, left
/// alone after 'sindri stop' (a clean exit). It runs as the user, in the user's session, so the keychain and the user's tools are there; it is not a system daemon.
/// </summary>
internal static class LaunchdPlist
{
    /// <summary>The variables carried from the installing shell into the job, when they are set: launchd starts a job with almost none.</summary>
    internal static readonly IReadOnlyList<string> Carried = [
        "PATH", "AW_STATE_DIR", "AW_SINDRI_HOME", "AW_SINDRI_PORT", "AW_SINDRI_REMOTE_PORT", "AW_SINDRI_REMOTE_HOST",
        "AW_SINDRI_SKILLS_DIR", "AW_SINDRI_PROFILE", "AW_SINDRI_JUDGE",
        "AW_TOOLKIT", "AW_WORKTREE_ROOT", "AW_LOG_LEVEL", "CLAUDE_CONFIG_DIR", "CODEX_HOME",
    ];

    /// <summary>The job's label, and the plist's file name without '.plist'.</summary>
    internal const string Label = "dev.sindri.serve";

    /// <summary>Seconds launchd waits before it starts a crashed serve again: a serve that can't take the lease (another one runs) doesn't spin.</summary>
    internal const int ThrottleSeconds = 30;

    /// <summary>
    /// Seconds launchd gives serve to end before it kills it. The limits of serve's own stop add up to 65: 20 for the launched sessions, 5 for the Temporal
    /// worker, 10 for the Temporal server and 30 for the web host (.NET's default). The other 25 are room to spare.
    /// </summary>
    internal const int ExitSeconds = 90;

    /// <summary>Octal 077 as launchd reads it: what serve creates is its owner's only, as after an ordinary start.</summary>
    internal const int Umask = 63;

    /// <summary>Where the plist goes under the user's home.</summary>
    /// <param name="home">The user's home directory.</param>
    /// <returns>~/Library/LaunchAgents/dev.sindri.serve.plist.</returns>
    internal static string PathUnder(string home) => Path.Combine(home, "Library", "LaunchAgents", Label + ".plist");

    /// <summary>The plist's text.</summary>
    /// <param name="sindri">The absolute path of the sindri command to run.</param>
    /// <param name="environment">The variables serve starts with (PATH and the AW_* ones that were set), in the order given.</param>
    /// <param name="log">The file serve's stdout and stderr go to.</param>
    /// <param name="once">The label of a job that runs serve one time and isn't started again; null for the installed job, which is back after a crash.</param>
    /// <returns>The XML.</returns>
    internal static string Text(string sindri, IReadOnlyList<KeyValuePair<string, string>> environment, string log, string? once = null)
    {
        var text = new StringBuilder()
            .Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n")
            .Append("<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n")
            .Append("<plist version=\"1.0\">\n<dict>\n")
            .Append("  <key>Label</key>\n  <string>").Append(once ?? Label).Append("</string>\n")
            .Append("  <key>ProgramArguments</key>\n  <array>\n    <string>").Append(Escape(sindri)).Append("</string>\n    <string>serve</string>\n  </array>\n")
            .Append("  <key>RunAtLoad</key>\n  <true/>\n")
            .Append(once is null ? $"  <key>KeepAlive</key>\n  <dict>\n    <key>SuccessfulExit</key>\n    <false/>\n  </dict>\n  <key>ThrottleInterval</key>\n  <integer>{ThrottleSeconds}</integer>\n" : string.Empty)
            .Append("  <key>ExitTimeOut</key>\n  <integer>").Append(ExitSeconds).Append("</integer>\n")
            .Append("  <key>Umask</key>\n  <integer>").Append(Umask).Append("</integer>\n")
            .Append("  <key>ProcessType</key>\n  <string>Interactive</string>\n");
        if (environment.Count > 0)
        {
            _ = text.Append("  <key>EnvironmentVariables</key>\n  <dict>\n");
            foreach (var (name, value) in environment)
            {
                _ = text.Append("    <key>").Append(Escape(name)).Append("</key>\n    <string>").Append(Escape(value)).Append("</string>\n");
            }

            _ = text.Append("  </dict>\n");
        }

        return text
            .Append("  <key>StandardOutPath</key>\n  <string>").Append(Escape(log)).Append("</string>\n")
            .Append("  <key>StandardErrorPath</key>\n  <string>").Append(Escape(log)).Append("</string>\n")
            .Append("</dict>\n</plist>\n").ToString();
    }

    private static string Escape(string value) => SecurityElement.Escape(value) ?? string.Empty;
}
