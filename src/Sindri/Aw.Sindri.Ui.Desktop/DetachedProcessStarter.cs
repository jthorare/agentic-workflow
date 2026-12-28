using System.Diagnostics;
using Aw.Kernel;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Desktop;

/// <summary>
/// Starts a program detached from the app, its output appended to the log (first-run spec decision 2). On Linux and macOS it
/// runs through /bin/sh with exec under umask 077, stdin from /dev/null and stdout and stderr appended to the log, in its own
/// session (perl's POSIX::setsid before the exec) so closing the app doesn't signal it; without /usr/bin/perl it is a plain exec.
/// </summary>
/// <param name="spawn">Starts the process (Process.Start unless a test swaps it).</param>
internal sealed class DetachedProcessStarter(Func<ProcessStartInfo, Process?>? spawn = null) : IProcessStarter
{
    private readonly Func<ProcessStartInfo, Process?> _spawn = spawn ?? (static info => Process.Start(info));

    private const string Perl = "/usr/bin/perl";
    private const string FailureCode = "SND-CLI-002";

    public event EventHandler<SindriExitedEventArgs>? Exited;

    public Result<Unit> Start(ProcessLaunch launch)
    {
        ArgumentNullException.ThrowIfNull(launch);
        if (OperatingSystem.IsWindows())
        {
            return Fail("starting Sindri detached isn't supported on Windows yet");
        }

        try
        {
            if (Path.GetDirectoryName(launch.LogPath) is { Length: > 0 } logs)
            {
                _ = Directory.CreateDirectory(logs);
            }

            var info = Info(launch);
#pragma warning disable CA2000 // the Exited handler disposes the process once it has ended
            var process = _spawn(info);
#pragma warning restore CA2000
            if (process is null)
            {
                return Fail("/bin/sh didn't start");
            }

            Watch(process, launch);
            return Unit.Value;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return Fail(e.Message);
        }
    }

    internal static ProcessStartInfo Info(ProcessLaunch launch)
    {
        var detach = File.Exists(Perl)
            ? $"exec {Perl} -MPOSIX -e 'POSIX::setsid() == -1 and die \"{FailureCode} setsid: $!\\n\"; exec @ARGV or die \"{FailureCode} exec $ARGV[0]: $!\\n\"'"
            : "exec";
        var info = new ProcessStartInfo("/bin/sh")
        {
            UseShellExecute = false,
            RedirectStandardInput = false,
        };
        info.ArgumentList.Add("-c");
        info.ArgumentList.Add($"umask 077; {detach} \"$0\" \"$@\" </dev/null >>\"$AW_START_LOG\" 2>&1");
        info.ArgumentList.Add(launch.Executable);
        foreach (var argument in launch.Arguments)
        {
            info.ArgumentList.Add(argument);
        }

        info.Environment["AW_START_LOG"] = launch.LogPath;

        return Enrich(Scrub(info), launch.Executable);
    }

    /// <summary>
    /// Fills in what a GUI launch (Finder, Spotlight, Dock, or a Linux desktop launcher) lacks: DOTNET_ROOT for the
    /// framework-dependent 'sindri' binary, the sibling toolkit binaries next to it (as the CLI wrapper exports),
    /// and standard user/Homebrew bin directories on PATH when missing. Never overwrites a value already set.
    /// </summary>
    /// <param name="info">The start info.</param>
    /// <param name="executable">The sindri executable being started.</param>
    /// <param name="userHome">Optional home directory override for tests.</param>
    /// <param name="directoryExists">Optional directory check override for tests.</param>
    /// <param name="fileExists">Optional file check override for tests.</param>
    /// <returns>The enriched start info.</returns>
    internal static ProcessStartInfo Enrich(
        ProcessStartInfo info,
        string executable,
        string? userHome = null,
        Func<string, bool>? directoryExists = null,
        Func<string, bool>? fileExists = null)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentException.ThrowIfNullOrEmpty(executable);
        var home = userHome ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var dirExists = directoryExists ?? Directory.Exists;
        var exists = fileExists ?? File.Exists;

        EnsureDotnetRoot(info, home, dirExists, exists);
        EnsureSiblingBinaries(info, executable, exists);
        EnsureToolPath(info, home, dirExists);
        return info;
    }

    private static void EnsureDotnetRoot(ProcessStartInfo info, string home, Func<string, bool> dirExists, Func<string, bool> exists)
    {
        if (HasValue(info, "DOTNET_ROOT"))
        {
            return;
        }

        string[] candidates =
        [
            Path.Combine(home, ".dotnet"),
            "/opt/homebrew/opt/dotnet/libexec",
            "/usr/local/share/dotnet",
            "/usr/share/dotnet",
        ];
        // A sentinel-only ~/.dotnet (created by dotnet CLI when the runtime lives in Homebrew or /usr/share/dotnet) has no
        // host/fxr or dotnet binary; setting DOTNET_ROOT to it breaks framework-dependent apphosts with exit 131.
        if (candidates.FirstOrDefault(d => exists(Path.Combine(d, "dotnet")) || dirExists(Path.Combine(d, "host", "fxr"))) is { } found)
        {
            info.Environment["DOTNET_ROOT"] = found;
        }
    }

    private static void EnsureSiblingBinaries(ProcessStartInfo info, string executable, Func<string, bool> exists)
    {
        if (ResolveBuildDir(executable) is not { Length: > 0 } dir)
        {
            return;
        }

        SetIfMissingAndExists(info, "AW_SINDRI_JUDGE", Path.Combine(dir, "judge"), exists);
        SetIfMissingAndExists(info, "AW_PACKETS_BIN", Path.Combine(dir, "aw-packets"), exists);
        SetIfMissingAndExists(info, "AW_UI_EVIDENCE_BIN", Path.Combine(dir, "ui-evidence"), exists);
    }

    private static void EnsureToolPath(ProcessStartInfo info, string home, Func<string, bool> dirExists)
    {
        var path = info.Environment.TryGetValue("PATH", out var existingPath) && existingPath is { Length: > 0 } ? existingPath : string.Empty;
        var parts = path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).ToList();
        var dotnetRoot = info.Environment.TryGetValue("DOTNET_ROOT", out var dr) ? dr ?? string.Empty : string.Empty;
        string[] extraDirs =
        [
            Path.Combine(home, ".local", "bin"),
            "/opt/homebrew/bin",
            "/opt/homebrew/sbin",
            "/usr/local/bin",
            dotnetRoot,
        ];
        var added = extraDirs.Where(d => d.Length > 0 && dirExists(d) && !parts.Contains(d, StringComparer.Ordinal)).ToList();
        if (added.Count > 0)
        {
            parts.AddRange(added);
            info.Environment["PATH"] = string.Join(Path.PathSeparator, parts);
        }
    }

    private static bool HasValue(ProcessStartInfo info, string name) =>
        info.Environment.TryGetValue(name, out var value) && value is { Length: > 0 };

    private static void SetIfMissingAndExists(ProcessStartInfo info, string name, string path, Func<string, bool> fileExists)
    {
        if (!HasValue(info, name) && fileExists(path))
        {
            info.Environment[name] = path;
        }
    }

    private static string? ResolveBuildDir(string executable)
    {
        try
        {
            if (File.ResolveLinkTarget(executable, returnFinalTarget: true) is { FullName: { Length: > 0 } resolved })
            {
                return ResolveDir(Path.GetDirectoryName(resolved));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // Fall back to the given path when the target cannot be resolved.
        }

        return ResolveDir(Path.GetDirectoryName(executable));
    }

    private static string? ResolveDir(string? dir)
    {
        if (string.IsNullOrEmpty(dir))
        {
            return dir;
        }

        try
        {
            if (Directory.ResolveLinkTarget(dir, returnFinalTarget: true) is { FullName: { Length: > 0 } resolved })
            {
                return resolved;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // Keep the directory as given when link resolution is unavailable.
        }

        return dir;
    }

    /// <summary>Takes out of the child's environment what the app's own driver left (#3643): serve must not see AW_UI_DRIVER*.</summary>
    /// <param name="info">The start info.</param>
    /// <returns>The same start info.</returns>
    internal static ProcessStartInfo Scrub(ProcessStartInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        foreach (var key in info.Environment.Keys.Where(static k => k.StartsWith("AW_UI_DRIVER", StringComparison.Ordinal)).ToList())
        {
            _ = info.Environment.Remove(key);
        }

        return info;
    }

    // The shell execs the program, so the pid is the program's own: its exit is the program's. The handler is set before
    // EnableRaisingEvents, which raises it at once for a process that already ended.
    private void Watch(Process process, ProcessLaunch launch)
    {
        process.Exited += (_, _) =>
        {
            var code = process.ExitCode;
            process.Dispose();
            Exited?.Invoke(this, new SindriExitedEventArgs(launch.Number, code));
        };
        process.EnableRaisingEvents = true;
    }

    private static Error Fail(string reason) => new(FailureCode, ErrorKind.Unavailable, reason);
}
