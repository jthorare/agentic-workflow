using System.Collections.Concurrent;
using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Data;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// The pre-push hook that makes a launched agent Step unable to push (line spec LN-LCH1). It sits in the hooks directory git resolves for the Step's
/// working directory (a linked worktree shares its repo's), so it refuses only where <see cref="LaunchEnvironment.Worktree"/> is set: the owner's own pushes pass.
/// Installs serialize per hook path in-process and write via a unique temp file + atomic rename so concurrent Step launches never observe a truncated or partial hook.
/// </summary>
internal static class PrePushGuard
{
    private const string Marker = "# aw-sindri pre-push guard (LN-LCH1)";
    private const int MaxTransientRetries = 5;
    private static readonly TimeSpan _retryDelay = TimeSpan.FromMilliseconds(15);

    private const UnixFileMode Mode =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
        | UnixFileMode.GroupRead | UnixFileMode.GroupExecute
        | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;

    private static readonly ConcurrentDictionary<string, SemaphoreSlim> _locks =
        new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

    private static readonly string _script =
        "#!/bin/sh\n"
        + Marker + "\n"
        + $"if [ -n \"${{{LaunchEnvironment.Worktree}:-}}\" ]; then\n"
        + $"  echo \"{SindriErrors.LaunchPushRefused.Code}: agent Steps can't push; Sindri pushes\" >&2\n"
        + "  exit 1\n"
        + "fi\n"
        + "exit 0\n";

    /// <summary>Installs the hook when none is there or the one there is ours; a directory that isn't a git checkout is left alone.</summary>
    /// <param name="workDir">The Step's working directory.</param>
    /// <param name="cancellationToken">Cancels the git query.</param>
    /// <returns>Null, or SND-LAUNCH-022 when a hook that isn't ours is in the way (it is never changed).</returns>
    internal static async ValueTask<Error?> Install(string workDir, CancellationToken cancellationToken)
    {
        if (await ViewerProcess.Output("git", ["-C", workDir, "rev-parse", "--git-path", "hooks"], cancellationToken).ConfigureAwait(false) is not { Length: > 0 } hooks)
        {
            return null;
        }

        var hooksDir = Path.GetFullPath(hooks, workDir);
        if (await InstallAt(hooksDir, cancellationToken).ConfigureAwait(false) is { } installError)
        {
            return installError;
        }

        // Repos with core.hooksPath inside the worktree (e.g. .husky/_) get an untracked pre-push file; exclude it in info/exclude so clean-checkout checks stay green.
        var relative = Path.GetRelativePath(Path.GetFullPath(workDir), Path.Combine(hooksDir, "pre-push")).Replace('\\', '/');
        if (!Path.IsPathRooted(relative) && !relative.StartsWith("..", StringComparison.Ordinal) && !relative.StartsWith(".git/", StringComparison.Ordinal))
        {
            return await StepFactWriter.Excluded(workDir, [relative], cancellationToken).ConfigureAwait(false);
        }

        return null;
    }

    /// <summary>Atomically installs the hook directly in <paramref name="hooksDirectory"/>.</summary>
    /// <param name="hooksDirectory">The resolved git hooks directory.</param>
    /// <param name="cancellationToken">Cancels the install.</param>
    /// <returns>Null, or SND-LAUNCH-022 when a foreign hook is in the way or the hook cannot be written.</returns>
    internal static async ValueTask<Error?> InstallAt(string hooksDirectory, CancellationToken cancellationToken)
    {
        var hook = Path.Combine(Path.GetFullPath(hooksDirectory), "pre-push");
        var gate = _locks.GetOrAdd(hook, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var existing = await ReadExisting(hook, cancellationToken).ConfigureAwait(false);
            if (existing is not null)
            {
                if (!existing.Contains(Marker, StringComparison.Ordinal))
                {
                    return SindriErrors.LaunchPrePushForeign.With($"{hook} is not Sindri's (fix: move it aside or fold its checks into the repo's own tooling; a Step is never launched over it)");
                }

                if (string.Equals(existing, _script, StringComparison.Ordinal) && HasRequiredMode(hook))
                {
                    return null;
                }
            }

            _ = Directory.CreateDirectory(hooksDirectory);
            await WriteAtomically(hooksDirectory, hook, cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.LaunchPrePushForeign.With($"the pre-push guard could not be written at {hook}: {e.Message}");
        }
        finally
        {
            _ = gate.Release();
        }
    }

    private static bool HasRequiredMode(string hook) =>
        OperatingSystem.IsWindows() || (FileModes.TryRead(hook) is { } current && current.HasFlag(Mode));

    private static async ValueTask<string?> ReadExisting(string hook, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                if (!File.Exists(hook))
                {
                    return null;
                }

                var text = await File.ReadAllTextAsync(hook, cancellationToken).ConfigureAwait(false);
                if (text.Length > 0 || attempt >= MaxTransientRetries)
                {
                    return text;
                }
            }
            catch (FileNotFoundException)
            {
                return null;
            }
            catch (DirectoryNotFoundException)
            {
                return null;
            }
            catch (IOException) when (attempt < MaxTransientRetries)
            {
                // transient sharing or cross-process replacement race: retry briefly
            }

            await Task.Delay(_retryDelay, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async ValueTask WriteAtomically(string hooksDirectory, string hook, CancellationToken cancellationToken)
    {
        var temp = Path.Combine(hooksDirectory, string.Create(CultureInfo.InvariantCulture, $".pre-push.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp"));
        var moved = false;
        try
        {
            await File.WriteAllTextAsync(temp, _script, cancellationToken).ConfigureAwait(false);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(temp, Mode);
            }

            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    File.Move(temp, hook, overwrite: true);
                    moved = true;
                    return;
                }
                catch (IOException) when (attempt < MaxTransientRetries)
                {
                    await Task.Delay(_retryDelay, cancellationToken).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            if (!moved)
            {
                TryDeleteTemp(temp);
            }
        }
    }

    private static void TryDeleteTemp(string temp)
    {
        try
        {
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // best-effort temp cleanup
        }
    }
}
