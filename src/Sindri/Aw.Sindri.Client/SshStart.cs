using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;

namespace Aw.Sindri.Client;

/// <summary>
/// Starting serve from an ssh login (issue 5561). macOS keeps the login keychain from a process of an ssh session, so serve is handed to launchd as a one-shot job in
/// the owner's login session. It is not installed: it doesn't start at the next login and launchd doesn't start it again. Linux needs no such step, because serve runs
/// in its own session and outlives the ssh one, except where logind is set to kill a user's processes at logout: there the start says what to run. Sindri never changes
/// that setting, and never turns lingering on.
/// </summary>
/// <param name="tool">Runs 'id', 'launchctl' and 'busctl'.</param>
/// <param name="isMacOs">Whether this is macOS.</param>
/// <param name="sindri">The sindri-server binary to run.</param>
/// <param name="home">The state directory.</param>
/// <param name="environment">Reads the variables the job carries.</param>
/// <param name="ownerFolder">Creates a folder only the owner can open.</param>
internal sealed class SshStart(DaemonTool tool, bool isMacOs, string sindri, string home, Func<string, string?> environment, Action<string> ownerFolder)
{
    private const string Launchctl = "/bin/launchctl";
    private string? _refused;

    /// <summary>Set by sshd in every session it opens.</summary>
    internal const string Variable = "SSH_CONNECTION";

    /// <summary>Gets the job's label: one per state directory, so a second Sindri never replaces the first one's job.</summary>
    internal string Label { get; } = LaunchdPlist.Label + ".once." + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(home)))[..12];

    private string PlistPath { get; } = Path.Combine(home, "serve-once.plist");

    private string Log { get; } = Path.Combine(home, "logs", "serve.log");

    /// <summary>Hands serve to the owner's macOS login session.</summary>
    /// <param name="cancellationToken">Stops the wait for a tool.</param>
    /// <returns>The job, or null when this isn't macOS or launchd has no login session to run it in: the caller then starts serve the ordinary way.</returns>
    internal async Task<Result<ILaunchedProcess>?> InLoginSession(CancellationToken cancellationToken)
    {
        if (!isMacOs || await Domain(cancellationToken).ConfigureAwait(false) is not { } domain)
        {
            return null;
        }

        // why: two starts at once would both see no job, and the second one's 'bootout' would end the first one's serve
        var alone = await Alone(cancellationToken).ConfigureAwait(false);
        if (alone.IsError)
        {
            return alone.Error;
        }

        var held = alone.Value;
        await using (held.ConfigureAwait(false))
        {
            var start = File.Exists(Log) ? new FileInfo(Log).Length : 0;
            return await Running(domain, start, cancellationToken).ConfigureAwait(false) ?? await Load(domain, start, cancellationToken).ConfigureAwait(false);
        }
    }

    // why loaded counts as running, not only a pid: launchd may not have started the process yet, and replacing the job would end another start's serve
    private async Task<Result<ILaunchedProcess>?> Running(string domain, long start, CancellationToken cancellationToken)
    {
        var job = await Print(domain, cancellationToken).ConfigureAwait(false);
        // why not a '? :': its null would become a successful result that holds nothing, and the job would never be loaded
        if (job.Length == 0 || Ended(job) || (Pid(job) is null && Fact(job, "last exit code") is null))
        {
            return null;
        }

        return new LoginJob(Pid(job) ?? 0, exited: false, Log, start, found: true);
    }

    private async Task<Result<ILaunchedProcess>?> Load(string domain, long start, CancellationToken cancellationToken)
    {
        Write();
        _ = await tool(Launchctl, ["bootout", $"{domain}/{Label}"], cancellationToken).ConfigureAwait(false);   // an ended job keeps its old arguments; "not loaded" is the usual answer
        var loaded = await tool(Launchctl, ["bootstrap", domain, PlistPath], cancellationToken).ConfigureAwait(false);
        if (loaded.ExitCode != 0)
        {
            _refused = string.Create(CultureInfo.InvariantCulture, $"exit {loaded.ExitCode}: {(loaded.Error.Length > 0 ? loaded.Error : loaded.Output)}");
            return null;
        }

        var now = await Print(domain, cancellationToken).ConfigureAwait(false);
        return new LoginJob(Pid(now) ?? 0, Ended(now), Log, start);
    }

    /// <summary>Gets how long a start waits for another start's lock.</summary>
    internal TimeSpan LockWait { get; init; } = TimeSpan.FromSeconds(10);

    // why a limit: a full disk or a broken state folder fails the same way as a held lock, and would hang the start without a word
    private async Task<Result<FileStream>> Alone(CancellationToken cancellationToken)
    {
        var path = Path.Combine(home, "serve-once.lock");
        var from = TimeProvider.System.GetTimestamp();
        while (true)
        {
            try
            {
                ownerFolder(home);
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (TimeProvider.System.GetElapsedTime(from) >= LockWait)
                {
                    return SindriErrors.StartFailed.With(
                        $"serve didn't start: {path} can't be locked, so another start holds it or the folder is broken or full ({e.Message})");
                }

                await Task.Delay(TimeSpan.FromMilliseconds(50), TimeProvider.System, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>What the owner should know about a serve started in this ssh session itself.</summary>
    /// <param name="cancellationToken">Stops the wait for a tool.</param>
    /// <returns>One line, or null when there is nothing to say.</returns>
    internal async Task<string?> Warning(CancellationToken cancellationToken)
    {
        if (isMacOs)
        {
            return await MacWarning(cancellationToken).ConfigureAwait(false);
        }

        var kills = await tool("/usr/bin/busctl",
            ["get-property", "org.freedesktop.login1", "/org/freedesktop/login1", "org.freedesktop.login1.Manager", "KillUserProcesses"], cancellationToken).ConfigureAwait(false);
        return kills.ExitCode == 0 && string.Equals(kills.Output, "b true", StringComparison.Ordinal)
            ? "note: this system ends your processes when you log out (KillUserProcesses=yes), and serve with them. To keep it, run 'loginctl enable-linger' once, then start it with 'systemd-run --user --scope sindri --headless'"
            : null;
    }

    private async Task<string> MacWarning(CancellationToken cancellationToken)
    {
        // why ask for the session itself: a refused job in a session that is there is another problem, and logging in wouldn't fix it
        if (_refused is { } why && await Domain(cancellationToken).ConfigureAwait(false) is { } domain
            && (await tool(Launchctl, ["print", domain], cancellationToken).ConfigureAwait(false)).ExitCode == 0)
        {
            return $"note: serve runs in this ssh session, because launchd refused the job in your login session ({why}). It can't read your login keychain";
        }

        return "note: serve runs in this ssh session, because macOS has no login session of yours to run it in. It can't read your login keychain until you log in at the Mac and run 'sindri stop', then 'sindri'";
    }

    private async Task<string?> Domain(CancellationToken cancellationToken)
    {
        var id = await tool("/usr/bin/id", ["-u"], cancellationToken).ConfigureAwait(false);
        return id.ExitCode == 0 && uint.TryParse(id.Output, NumberStyles.None, CultureInfo.InvariantCulture, out var uid)
            ? "gui/" + uid.ToString(CultureInfo.InvariantCulture)
            : null;
    }

    private async Task<string> Print(string domain, CancellationToken cancellationToken)
    {
        var answer = await tool(Launchctl, ["print", $"{domain}/{Label}"], cancellationToken).ConfigureAwait(false);
        return answer.ExitCode == 0 ? answer.Output : string.Empty;
    }

    private void Write()
    {
        ownerFolder(home);
        ownerFolder(Path.Combine(home, "logs"));
        OwnLog();
        var carried = LaunchdPlist.Carried.Select(name => KeyValuePair.Create(name, environment(name) ?? string.Empty))
            .Where(static pair => pair.Value.Length > 0).ToList();
        File.WriteAllText(PlistPath, LaunchdPlist.Text(sindri, carried, Log, Label));
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(PlistPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    // why before the load: launchd would create the log itself, readable by others
    private void OwnLog()
    {
        using (new FileStream(Log, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite))
        {
        }

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(Log, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    // 'launchctl print' has one 'name = value' line per fact: "pid = 812" while it runs, "last exit code = 1" once it ended, "(never exited)" before
    private static int? Pid(string print) => int.TryParse(Fact(print, "pid"), NumberStyles.None, CultureInfo.InvariantCulture, out var pid) ? pid : null;

    private static bool Ended(string print) => Pid(print) is null && Fact(print, "last exit code") is { } code && code != "(never exited)";

    private static string? Fact(string print, string name) =>
        print.Split('\n', StringSplitOptions.TrimEntries).FirstOrDefault(l => l.StartsWith(name + " = ", StringComparison.Ordinal))?[(name.Length + 3)..];
}
