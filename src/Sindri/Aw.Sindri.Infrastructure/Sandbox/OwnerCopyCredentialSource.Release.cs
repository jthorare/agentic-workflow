using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sandbox.Credentials;

namespace Aw.Sindri.Infrastructure.Sandbox;

internal sealed partial class OwnerCopyCredentialSource
{
    private const string LoginDirectory = "/login";

    // What Sindri itself puts beside the sign-in: a directory with nothing else holds nothing anyone reads later.
    private static readonly string[] _ownFiles = [StaleMark, SessionHookFiles.ClaudeFile, SessionHookFiles.CodexFile];

    /// <inheritdoc />
    public void Release(LoginHandle handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        if (!handle.Value.StartsWith(_launches + "/", StringComparison.Ordinal) || !handle.Value.EndsWith(LoginDirectory, StringComparison.Ordinal) || handle.Value.Contains("..", StringComparison.Ordinal))
        {
            return;   // not a copy this source made
        }

        if (!IsRealDirectory(handle.Value))
        {
            return;
        }

        // why: the hook file too: it is a copy of the owner's settings, which can hold keys of their own
        foreach (var file in SignInFiles(handle.Value).Append($"{handle.Value}/{SessionHookFiles.ClaudeFile}").Append($"{handle.Value}/{SessionHookFiles.CodexFile}"))
        {
            TryDeleteFile(file);
        }

        if (HoldsOnlyOwnFiles(handle.Value))
        {
            TryDelete(handle.Value);
        }

        var parent = Path.GetDirectoryName(handle.Value);
        if (parent is not null && Directory.Exists(parent) && !Directory.EnumerateFileSystemEntries(parent).Any())
        {
            TryDelete(parent);
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<LaunchId> Copies() => !Directory.Exists(_launches)
        ? []
        : [.. CopyLaunches().Where(copy => SignInFiles(copy.Directory).Any()).Select(copy => copy.Launch)];

    /// <summary>
    /// Removes the copies of launches that are no longer live: what a crash left. A launch is live from <see cref="Prepare"/> until
    /// <see cref="Release"/>, so a copy younger than <see cref="OwnerCopyOptions.SweepGrace"/> is left alone even when nothing knows the launch yet.
    /// </summary>
    /// <param name="isLive">Whether the launch still has a live session.</param>
    /// <returns>How many copies were removed.</returns>
    public int SweepStale(Func<LaunchId, bool> isLive)
    {
        ArgumentNullException.ThrowIfNull(isLive);
        var removed = 0;
        foreach (var (launch, login) in CopyLaunches())
        {
            if (SignInFiles(login).Any() && !isLive(launch) && _clock.GetUtcNow() - PreparedAt(login) >= OwnerCopyOptions.SweepGrace)
            {
                Release(new LoginHandle(login));
                removed++;
            }
        }

        return removed;
    }

    // The session can write its copy directory, so a link it put there is never followed: that would delete the owner's own files.
    private static bool IsRealDirectory(string directory) => new DirectoryInfo(directory) is { Exists: true, LinkTarget: null };

    private static IEnumerable<string> SignInFiles(string login)
    {
        foreach (var directory in new[] { login, login + "/backups" }.Where(IsRealDirectory))
        {
            foreach (var file in Directory.EnumerateFiles(directory).Where(file => IsLoginFile(Path.GetFileName(file))))
            {
                yield return file;
            }
        }

        foreach (var name in new[] { AntigravityLogin.TokenFile, AntigravityLogin.McpConfigFile })
        {
            var file = login + name;
            if (IsRealDirectory(Path.GetDirectoryName(file)!) && File.Exists(file))   // why: the two names always have a folder
            {
                yield return file;
            }
        }
    }

    private static bool HoldsOnlyOwnFiles(string login) =>
        Directory.EnumerateFiles(login, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.None })
            .All(file => _ownFiles.Contains(Path.GetFileName(file), StringComparer.Ordinal));

    private static void TryDeleteFile(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // already gone, or in use: the sweep tries again
        }
    }

    private static void TryDelete(string directory)
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // already gone, or in use: the sweep tries again
        }
    }

    private IEnumerable<(LaunchId Launch, string Directory)> CopyLaunches()
    {
        if (!Directory.Exists(_launches))
        {
            yield break;
        }

        foreach (var directory in Directory.EnumerateDirectories(_launches))
        {
            if (LaunchId.TryParse(Path.GetFileName(directory), provider: null, out var launch) && IsRealDirectory(directory + LoginDirectory))
            {
                yield return (launch, directory + LoginDirectory);
            }
        }
    }
}
