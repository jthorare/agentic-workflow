using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;

namespace Aw.Sindri.Host.Daemon;

/// <summary>
/// Installs and removes the macOS LaunchAgent for 'sindri serve' (boards PR 13): writes the plist under the user's ~/Library/LaunchAgents and loads it into
/// the user's own launchd domain ('gui/&lt;uid&gt;'), so serve is back after a login, a reboot or a crash and the remote port with it. On any other system it
/// installs nothing and says so (SND-REMOTE-006). Both steps can be run again: install replaces what is loaded, remove of nothing is fine.
/// </summary>
/// <param name="tool">Runs 'id' and 'launchctl'.</param>
/// <param name="isMacOs">Whether this is macOS.</param>
/// <param name="home">The user's home directory.</param>
internal sealed class ServeDaemonInstaller(DaemonTool tool, bool isMacOs, string home)
{
    private const string Launchctl = "/bin/launchctl";
    private const string Id = "/usr/bin/id";

    /// <summary>The variables carried from the installing shell into the job, when they are set: launchd starts a job with almost none.</summary>
    internal static readonly IReadOnlyList<string> Carried = [
        "PATH", "AW_STATE_DIR", "AW_SINDRI_HOME", "AW_SINDRI_PORT", "AW_SINDRI_REMOTE_PORT", "AW_SINDRI_REMOTE_HOST", "AW_SINDRI_SKILLS_DIR", "AW_SINDRI_PROFILE", "AW_SINDRI_JUDGE",
        "AW_TOOLKIT", "AW_WORKTREE_ROOT", "AW_LOG_LEVEL", "CLAUDE_CONFIG_DIR", "CODEX_HOME",
    ];   // why only names: the plist is a file on disk, so no variable that can hold a token is carried

    /// <summary>Gets where the plist is written.</summary>
    internal string PlistPath { get; } = LaunchdPlist.PathUnder(home);

    /// <summary>What an install would write and run, for --dry-run. Writes nothing.</summary>
    /// <param name="sindri">The sindri command the job runs.</param>
    /// <param name="environment">Reads the variables to carry.</param>
    /// <param name="log">The job's log file.</param>
    /// <returns>The plan, or the refusal on a system that isn't macOS.</returns>
    internal Result<ServeDaemonPlan> Plan(string sindri, Func<string, string?> environment, string log)
    {
        ArgumentNullException.ThrowIfNull(environment);
        if (Refusal() is { } refused)
        {
            return refused;
        }

        var carried = Carried.Select(name => KeyValuePair.Create(name, environment(name) ?? string.Empty)).Where(static pair => pair.Value.Length > 0).ToList();
        return new ServeDaemonPlan(PlistPath, LaunchdPlist.Text(sindri, carried, log),
            [$"{Launchctl} bootout gui/<uid>/{LaunchdPlist.Label}", $"{Launchctl} bootstrap gui/<uid> {PlistPath}"]);
    }

    /// <summary>Writes the plist and loads it, replacing a job loaded before.</summary>
    /// <param name="plan">What <see cref="Plan"/> answered.</param>
    /// <param name="cancellationToken">Stops the wait for a tool.</param>
    /// <returns>Success, or SND-REMOTE-006 with what launchd said.</returns>
    internal async Task<Result<Unit>> Install(ServeDaemonPlan plan, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (Refusal() is { } refused)
        {
            return refused;
        }

        var domain = await Domain(cancellationToken).ConfigureAwait(false);
        if (domain.IsError)
        {
            return domain.Error;
        }

        try
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(PlistPath) ?? home);
            var staged = PlistPath + ".tmp";
            await File.WriteAllTextAsync(staged, plan.Plist, cancellationToken).ConfigureAwait(false);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(staged, UnixFileMode.UserRead | UnixFileMode.UserWrite);   // 0600: the plist names paths of this home
            }

            File.Move(staged, PlistPath, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.RemoteDaemonUnavailable.With($"{PlistPath} can't be written: {e.Message} (fix: check the folder's permissions, then run 'sindri serve install-daemon' again)");
        }

        // why: a job loaded from an older plist keeps its old arguments until it is booted out; "not loaded" is the usual answer and not a failure
        _ = await tool(Launchctl, ["bootout", $"{domain.Value}/{LaunchdPlist.Label}"], cancellationToken).ConfigureAwait(false);
        var loaded = await tool(Launchctl, ["bootstrap", domain.Value, PlistPath], cancellationToken).ConfigureAwait(false);
        return loaded.ExitCode == 0
            ? Unit.Value
            : SindriErrors.RemoteDaemonUnavailable.With($"launchctl bootstrap {domain.Value} failed with exit {loaded.ExitCode.ToString(CultureInfo.InvariantCulture)}: {Said(loaded)} (fix: read the message, then run 'sindri serve install-daemon' again; the plist is at {PlistPath})");
    }

    /// <summary>Unloads the job and deletes the plist. Nothing loaded and no file is success.</summary>
    /// <param name="cancellationToken">Stops the wait for a tool.</param>
    /// <returns>Whether a plist was there, or SND-REMOTE-006.</returns>
    internal async Task<Result<bool>> Remove(CancellationToken cancellationToken)
    {
        if (Refusal() is { } refused)
        {
            return refused;
        }

        var domain = await Domain(cancellationToken).ConfigureAwait(false);
        if (domain.IsError)
        {
            return domain.Error;
        }

        _ = await tool(Launchctl, ["bootout", $"{domain.Value}/{LaunchdPlist.Label}"], cancellationToken).ConfigureAwait(false);
        try
        {
            var was = File.Exists(PlistPath);
            File.Delete(PlistPath);
            return was;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.RemoteDaemonUnavailable.With($"{PlistPath} can't be deleted: {e.Message} (fix: delete it yourself; the job is unloaded)");
        }
    }

    private Error? Refusal() => isMacOs
        ? null
        : SindriErrors.RemoteDaemonUnavailable.With("The serve daemon is a macOS LaunchAgent, and this isn't macOS: nothing was installed (fix: start serve yourself with 'sindri --headless', or from a systemd user unit you write)");

    private async Task<Result<string>> Domain(CancellationToken cancellationToken)
    {
        var id = await tool(Id, ["-u"], cancellationToken).ConfigureAwait(false);
        return id.ExitCode == 0 && uint.TryParse(id.Output, NumberStyles.None, CultureInfo.InvariantCulture, out var uid)
            ? "gui/" + uid.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : SindriErrors.RemoteDaemonUnavailable.With($"'id -u' didn't answer a user id: {Said(id)} (fix: run 'sindri serve install-daemon' from your own login session)");
    }

    private static string Said(DaemonToolResult result) => result.Error.Length > 0 ? result.Error : result.Output.Length > 0 ? result.Output : "no message";
}
