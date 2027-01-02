using System.Text;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// The per-launch script a tmux session runs (#1765): the session's environment and argv live in a 0600 file in a 0700
/// directory instead of on the 'new-session' command line, which tmux caps near 16 KB. The script deletes its own
/// directory as its first step, so the env (which can carry a secret) is gone before the command runs.
/// </summary>
internal static class TmuxLaunchScript
{
    private const string FileName = "launch.sh";

    /// <summary>Writes the script into a fresh private directory under <paramref name="root"/>.</summary>
    /// <param name="root">The directory to make the per-launch directory in.</param>
    /// <param name="session">The session to run.</param>
    /// <returns>The path of the script's directory; <see cref="PathOf"/> gives the script.</returns>
    internal static string Write(string root, HostSession session)
    {
        _ = Directory.CreateDirectory(root);
        var dir = Path.Combine(root, "snd-" + Guid.NewGuid().ToString("N")[..12]);
        if (OperatingSystem.IsWindows())
        {
            _ = Directory.CreateDirectory(dir);
        }
        else
        {
            _ = Directory.CreateDirectory(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);   // 0700 from the start, never 0755 for a moment
        }

        try
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            using var file = new FileStream(PathOf(dir), options);
            using var writer = new StreamWriter(file, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)) { NewLine = "\n" };
            writer.Write(Text(dir, session));
        }
        catch
        {
            DeleteQuietly(dir);
            throw;
        }

        return dir;
    }

    /// <summary>The script inside <paramref name="dir"/>.</summary>
    /// <param name="dir">A directory <see cref="Write"/> returned.</param>
    /// <returns>The script's path.</returns>
    internal static string PathOf(string dir) => Path.Combine(dir, FileName);

    /// <summary>The script text: one braced block, so sh has parsed all of it before the first command (the delete) removes the file.</summary>
    /// <param name="dir">The directory the script deletes.</param>
    /// <param name="session">The session to run.</param>
    /// <returns>The script.</returns>
    internal static string Text(string dir, HostSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var script = new StringBuilder("{\n");
        _ = script.Append("rm -rf -- ").Append(Quote(dir)).Append('\n');
        if (session.CleanEnvironment)
        {
            AppendClean(script, session);
            return script.ToString();
        }

        AppendInherited(script, session);
        return script.ToString();
    }

    private static void AppendClean(StringBuilder script, HostSession session)
    {
        _ = script.Append("exec env -i \"TERM=${TERM:-tmux-256color}\" ");
        if (!session.Env.ContainsKey("COLORTERM"))
        {
            _ = script.Append("'COLORTERM=truecolor' ");
        }

        foreach (var (key, value) in session.Env)
        {
            _ = script.Append(Quote(key + "=" + SafeValue(key, value))).Append(' ');
        }

        _ = script.AppendJoin(' ', session.Argv.Select(Quote)).Append("\n}\n");
    }

    private static void AppendInherited(StringBuilder script, HostSession session)
    {
        _ = script.Append("if [ -z \"${TERM:-}\" ] || [ \"$TERM\" = dumb ]; then export TERM=tmux-256color; fi\n");
        if (!session.Env.ContainsKey("COLORTERM"))
        {
            _ = script.Append("export COLORTERM=truecolor\n");
        }

        // why: the server keeps the environment of whoever started it, so this can name a Rex pane this agent does not run in
        _ = script.Append("unset REX_BLOCK\n");
        AppendUnsetMarks(script);
        foreach (var (key, value) in session.Env)
        {
            _ = script.Append("export ").Append(key).Append('=').Append(Quote(SafeValue(key, value))).Append('\n');
        }

        _ = script.Append("exec ").AppendJoin(' ', session.Argv.Select(Quote)).Append("\n}\n");
    }

    // why: and it can name the session that started Sindri, also one an older Sindri left in a server that still runs (issue 6944); this launch's own values are exported after
    private static void AppendUnsetMarks(StringBuilder script) =>
        _ = script.Append("if [ -n \"${").Append(SessionMarks.ClaudeSession).Append(":-}\" ]; then unset ").AppendJoin(' ', SessionMarks.FromAClaudeSession).Append("; fi\n")
            .Append("unset ").AppendJoin(' ', SessionMarks.Always).Append('\n')
            .Append("for v in $(env | sed -n 's/^\\(").Append(SessionMarks.PluginPrefix).Append("[A-Za-z0-9_]*\\)=.*/\\1/p'); do unset \"$v\"; done\n");

    private static string SafeValue(string key, string value) =>
        string.Equals(key, "TERM", StringComparison.Ordinal) && (string.IsNullOrWhiteSpace(value) || string.Equals(value, "dumb", StringComparison.OrdinalIgnoreCase))
            ? "tmux-256color"
            : value;

    /// <summary>Removes <paramref name="dir"/>; an IO error is ignored (best effort).</summary>
    /// <param name="dir">The directory.</param>
    internal static void DeleteQuietly(string dir)
    {
        try
        {
            Directory.Delete(dir, recursive: true);
        }
        catch (IOException)
        {
            // best effort
        }
        catch (UnauthorizedAccessException)
        {
            // best effort
        }
    }

    private static string Quote(string value) => "'" + value.Replace("'", "'\\''", StringComparison.Ordinal) + "'";
}
