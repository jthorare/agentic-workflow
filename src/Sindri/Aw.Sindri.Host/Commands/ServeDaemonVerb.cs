using Aw.Kernel;
using Aw.Sindri.Host.Daemon;
using Aw.Sindri.Infrastructure;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri serve install-daemon [--remove] [--dry-run]' (boards PR 13): the macOS LaunchAgent that starts 'sindri serve' at login and again after a crash.
/// --dry-run prints the plist and the launchctl commands and changes nothing; --remove unloads and deletes it. It needs no control plane and no container.
/// Exit 0 done, 1 launchd or the file system refused, 2 usage or a system that isn't macOS (SND-REMOTE-006).
/// </summary>
internal static class ServeDaemonVerb
{
    internal const string Usage = "usage: sindri serve install-daemon [--remove] [--dry-run]";

    internal static async Task<int> Run(string[] args, Func<string, string?> environment, ServeDaemonInstaller installer, (TextWriter Out, TextWriter Error) console, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(installer);
        var (remove, dryRun) = (args.Contains("--remove", StringComparer.Ordinal), args.Contains("--dry-run", StringComparer.Ordinal));
        if (args.Any(static a => a is not ("--remove" or "--dry-run")) || args.Length > (remove ? 1 : 0) + (dryRun ? 1 : 0))
        {
            await console.Error.WriteLineAsync(Usage).ConfigureAwait(false);
            return 2;
        }

        var settings = SettingsFromEnvironment.Read(environment);
        var plan = installer.Plan(Sindri(environment), environment, Path.Combine(settings.Home, "logs", "serve-daemon.log"));
        if (plan.IsError)
        {
            return await Fail(console.Error, plan.Error, 2).ConfigureAwait(false);
        }

        if (dryRun)
        {
            await console.Out.WriteAsync(remove
                ? $"would run: /bin/launchctl bootout gui/<uid>/{LaunchdPlist.Label}\nwould delete: {plan.Value.Path}\n"
                : $"would write: {plan.Value.Path}\n{plan.Value.Plist}would run: {string.Join("\nwould run: ", plan.Value.Commands)}\n").ConfigureAwait(false);
            return 0;
        }

        if (remove)
        {
            return await Remove(installer, plan.Value, console, ct).ConfigureAwait(false);
        }

        var installed = await installer.Install(plan.Value, ct).ConfigureAwait(false);
        if (installed.IsError)
        {
            return await Fail(console.Error, installed.Error, 1).ConfigureAwait(false);
        }

        await console.Out.WriteLineAsync($"installed {plan.Value.Path}; serve starts at login and after a crash (remove: sindri serve install-daemon --remove)").ConfigureAwait(false);
        return 0;
    }

    private static async Task<int> Remove(ServeDaemonInstaller installer, ServeDaemonPlan plan, (TextWriter Out, TextWriter Error) console, CancellationToken ct)
    {
        var removed = await installer.Remove(ct).ConfigureAwait(false);
        if (removed.IsError)
        {
            return await Fail(console.Error, removed.Error, 1).ConfigureAwait(false);
        }

        await console.Out.WriteLineAsync(removed.Value ? $"removed {plan.Path}; serve no longer starts at login" : "no serve daemon was installed").ConfigureAwait(false);
        return 0;
    }

    /// <summary>The installer over the real tools and this user's home.</summary>
    internal static ServeDaemonInstaller Real() =>
        new(ProcessDaemonTool.Run, OperatingSystem.IsMacOS(), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    // why: the wrapper in ~/.local/bin follows upgrades (install-cs.sh re-points it); the running binary's own path is one build's folder
    private static string Sindri(Func<string, string?> environment)
    {
        var wrapper = Path.Combine(environment("HOME") ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin", "sindri");
        return File.Exists(wrapper) ? wrapper : Environment.ProcessPath ?? wrapper;
    }

    private static async Task<int> Fail(TextWriter stderr, Error error, int exit)
    {
        await stderr.WriteLineAsync($"{error.Code}: {error.Message}").ConfigureAwait(false);
        return exit;
    }
}
