using System.Collections.Concurrent;
using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Data;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// The pre-push hook of a launched agent Step: the Step pushes with the owner's own GitHub login, but never straight to main, master or the remote's default branch, and only commits the secret
/// scan ('sindri scrub --pushed') passed. It sits in the hooks directory git resolves for the Step's working directory (a linked worktree shares its repo's), so it acts only where
/// <see cref="LaunchEnvironment.Worktree"/> is set: the owner's own pushes pass. It replaces the earlier hook with the same marker, which refused every push. A hook that isn't Sindri's is left alone.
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
        + $"[ -n \"${{{LaunchEnvironment.Worktree}:-}}\" ] || {{ cat >/dev/null; exit 0; }}\n"   // why: read the refs git sends first, so the writer never meets a closed pipe
        + "default=$(git symbolic-ref -q \"refs/remotes/$1/HEAD\" 2>/dev/null)\n"
        + "default=${default#\"refs/remotes/$1/\"}\n"
        + "refused() { echo \"git push refused, nothing was pushed: $1\" >&2; exit 1; }\n"
        + "set --\n"   // git's own arguments (the remote's name and URL) make room for the refs to scan
        + "while read -r lref lsha rref rsha || [ -n \"$rref\" ]; do\n"
        + "  case \"$rref\" in refs/heads/main|refs/heads/master|\"refs/heads/${default:-main}\") refused \"a Step does not push straight to $rref; push a branch and open a pull request\" ;; esac\n"
        + "  case \"$lsha\" in *[!0]*) set -- \"$@\" \"$lsha:$rsha\" ;; esac\n"
        + "done\n"
        + "[ $# -gt 0 ] || exit 0\n"
        + "command -v sindri >/dev/null 2>&1 || refused \"the secret scan cannot run, because sindri is not on PATH\"\n"
        + "sindri scrub --pushed \"$@\" </dev/null >&2 || refused \"the secret scan did not pass; its reason is above\"\n"
        + "exit 0\n";

    /// <summary>Installs the hook when none is there or the one there is ours; a directory that isn't a git checkout is left alone.</summary>
    /// <param name="workDir">The Step's working directory.</param>
    /// <param name="cancellationToken">Cancels the git query.</param>
    /// <returns>Null, also when a hook that isn't ours is in the way (it is never changed); SND-LAUNCH-022 when ours cannot be written.</returns>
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
    /// <returns>Null, also when a foreign hook is in the way; SND-LAUNCH-022 when the hook cannot be written.</returns>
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
                    return null;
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
