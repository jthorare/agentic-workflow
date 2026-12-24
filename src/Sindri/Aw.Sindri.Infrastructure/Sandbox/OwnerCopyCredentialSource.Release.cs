using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sandbox.Credentials;
using Microsoft.Extensions.Logging;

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
        if (!IsLaunchCopy(handle.Value))
        {
            return;   // not a copy this source made, or a link stands where a folder should
        }

        // why: the hook file too: it is a copy of the owner's settings, which can hold keys of their own
        foreach (var file in SignInFiles(handle.Value).Append($"{handle.Value}/{SessionHookFiles.ClaudeFile}").Append($"{handle.Value}/{SessionHookFiles.CodexFile}"))
        {
            TryDeleteFile(handle.Value, file);
        }

        TryRemoveEmptied(handle.Value);
    }

    /// <inheritdoc />
    public IReadOnlyList<LaunchId> Copies() => [.. CopyLaunches().Where(copy => SignInFiles(copy.Directory).Count > 0).Select(copy => copy.Launch)];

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
            if (SignInFiles(login).Count > 0 && !isLive(launch) && IsPastGrace(login))
            {
                Release(new LoginHandle(login));
                removed += SignInFiles(login).Count == 0 ? 1 : 0;
            }
        }

        return removed;
    }

    // The session can write here, so a link it put in place of a folder is never followed: that would delete somebody else's files.
    private static bool IsRealDirectory(string directory) => new DirectoryInfo(directory) is { Exists: true, LinkTarget: null };

    // 'launches/<launch id>/login', each folder below 'launches' a real one.
    private bool IsLaunchCopy(string login)
    {
        var full = Path.GetFullPath(login);   // why: a home written with a trailing slash puts '//' in both paths
        var launch = Path.GetDirectoryName(full);
        return launch is not null
            && string.Equals(full, launch + LoginDirectory, StringComparison.Ordinal)
            && string.Equals(Path.GetDirectoryName(launch), Path.GetFullPath(_launches), StringComparison.Ordinal)
            && LaunchId.TryParse(Path.GetFileName(launch), provider: null, out _)
            && IsRealDirectory(launch) && IsRealDirectory(full);
    }

    private List<string> SignInFiles(string login)
    {
        var found = new List<string>();
        foreach (var directory in new[] { login, login + "/backups" })
        {
            try
            {
                if (IsRealDirectory(directory))
                {
                    found.AddRange(Directory.EnumerateFiles(directory).Where(file => IsLoginFile(Path.GetFileName(file))));
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                LogFailed(Log, "listing", Path.GetFileName(directory), e.GetType().Name);
            }
        }

        foreach (var name in new[] { AntigravityLogin.TokenFile, AntigravityLogin.McpConfigFile })
        {
            var file = login + name;
            if (IsRealDirectory(Path.GetDirectoryName(file)!) && File.Exists(file))   // why: the two names always have a folder
            {
                found.Add(file);
            }
        }

        return found;
    }

    // why: the folders are checked again right before each delete; .NET has no delete relative to an opened folder
    private void TryDeleteFile(string login, string file)
    {
        try
        {
            if (IsLaunchCopy(login) && IsRealDirectory(Path.GetDirectoryName(file)!))   // why: a file path always has a folder
            {
                File.Delete(file);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogFailed(Log, "deleting", Path.GetFileName(file), e.GetType().Name);   // the sweep tries again
        }
    }

    // A copy folder with nothing of its own goes whole, and the launch folder when that leaves it empty.
    private void TryRemoveEmptied(string login)
    {
        try
        {
            // why: no link is listed or followed: a Mac plan puts links to the owner's folders in here
            var everything = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
            if (IsLaunchCopy(login) && Directory.EnumerateFiles(login, "*", everything).All(file => _ownFiles.Contains(Path.GetFileName(file), StringComparer.Ordinal)))
            {
                Directory.Delete(login, recursive: true);
                var launch = Path.GetDirectoryName(login)!;   // why: a launch copy always has a parent
                if (!Directory.EnumerateFileSystemEntries(launch).Any())
                {
                    Directory.Delete(launch);
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogFailed(Log, "removing", "login", e.GetType().Name);
        }
    }

    // A copy with no mark is as old as its folder, never old at once.
    private bool IsPastGrace(string login)
    {
        try
        {
            var mark = login + "/" + StaleMark;
            var made = File.Exists(mark) ? File.GetLastWriteTimeUtc(mark) : Directory.GetLastWriteTimeUtc(login);
            return _clock.GetUtcNow() - new DateTimeOffset(made, TimeSpan.Zero) >= OwnerCopyOptions.SweepGrace;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogFailed(Log, "reading", StaleMark, e.GetType().Name);
            return false;
        }
    }

    private List<(LaunchId Launch, string Directory)> CopyLaunches()
    {
        var found = new List<(LaunchId, string)>();
        try
        {
            if (!Directory.Exists(_launches))
            {
                return found;
            }

            foreach (var directory in Directory.EnumerateDirectories(_launches))
            {
                if (LaunchId.TryParse(Path.GetFileName(directory), provider: null, out var launch) && IsLaunchCopy(directory + LoginDirectory))
                {
                    found.Add((launch, directory + LoginDirectory));
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogFailed(Log, "listing", "launches", e.GetType().Name);
        }

        return found;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cleaning up a sign-in copy: {Step} '{Name}' failed with {Error}")]
    private static partial void LogFailed(ILogger logger, string step, string name, string error);
}
