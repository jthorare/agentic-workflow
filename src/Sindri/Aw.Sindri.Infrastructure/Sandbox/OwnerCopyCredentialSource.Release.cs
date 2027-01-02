using System.Globalization;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sandbox.Credentials;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Infrastructure.Sandbox;

internal sealed partial class OwnerCopyCredentialSource
{
    private const string LoginDirectory = "/login";

    // What Sindri itself puts beside the sign-in: a directory with nothing else holds nothing anyone reads later.
    private static readonly string[] _ownFiles = [StaleMark, SessionHookFiles.ClaudeFile, SessionHookFiles.CodexFile];

    private const int NotFound = 2;   // ENOENT, the same on Linux and macOS

    /// <summary>Runs right before a file is deleted: a test changes the folders here.</summary>
    internal Action<string>? BeforeDelete { get; set; }

    /// <inheritdoc />
    public void Release(LoginHandle handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        var login = Path.GetFullPath(handle.Value);   // why: a doubled separator must not make a copy look foreign
        var launch = Path.GetDirectoryName(login);
        if (launch is null || !string.Equals(Path.GetDirectoryName(launch), _launches, StringComparison.Ordinal))
        {
            LogSkipped(Log, "the path is not under the launches folder");
            return;
        }

        if (!Path.Exists(login))
        {
            return;   // no copy was made for this launch
        }

        if (!IsLaunchCopy(login))
        {
            LogSkipped(Log, "it is not a real launch folder");
            return;
        }

        DeleteCopy(launch, login);
    }

    // why: deletes relative to the opened folder
    private void DeleteCopy(string launch, string login)
    {
        using var launches = OpenedFolder.Open(_launches);
        using var launchFolder = launches?.Child(Path.GetFileName(launch));
        using var loginFolder = launchFolder?.Child(Path.GetFileName(login));
        if (launches is null || launchFolder is null || loginFolder is null)
        {
            LogSkipped(Log, "its folder could not be opened");
            return;
        }

        // why: the hook file too: it is a copy of the owner's settings, which can hold keys of their own
        foreach (var file in SignInFiles(login).Append($"{login}/{SessionHookFiles.ClaudeFile}").Append($"{login}/{SessionHookFiles.CodexFile}"))
        {
            TryDeleteFile(loginFolder, Path.GetRelativePath(login, file));
        }

        if (HoldsOnlyOwnFiles(login) && TryEmpty(loginFolder, login) && launchFolder.DeleteFolder(Path.GetFileName(login)) == 0)
        {
            _ = launches.DeleteFolder(Path.GetFileName(launch));   // why: fails, rightly, while the launch folder holds anything else
        }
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

    // A link standing where a folder should be is not a real folder.
    private static bool IsRealDirectory(string directory) => new DirectoryInfo(directory) is { Exists: true, LinkTarget: null };

    // 'launches/<launch id>/login', each folder below 'launches' a real one.
    private bool IsLaunchCopy(string login)
    {
        var launch = Path.GetDirectoryName(login);
        return launch is not null
            && string.Equals(login, launch + LoginDirectory, StringComparison.Ordinal)
            && string.Equals(Path.GetDirectoryName(launch), _launches, StringComparison.Ordinal)
            && LaunchId.TryParse(Path.GetFileName(launch), provider: null, out _)
            && IsRealDirectory(launch) && IsRealDirectory(login);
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

    // 'relative' is below the opened login folder; every folder on the way is opened from it.
    private void TryDeleteFile(OpenedFolder login, string relative) => TryDeleteBelow(login, relative.Split('/'), relative);

    private void TryDeleteBelow(OpenedFolder folder, ReadOnlySpan<string> parts, string relative)
    {
        if (parts.Length > 1)
        {
            using var child = folder.Child(parts[0]);
            if (child is not null)   // not there, or a link: nothing is deleted through it
            {
                TryDeleteBelow(child, parts[1..], relative);
            }

            return;
        }

        BeforeDelete?.Invoke(relative);
        if (folder.DeleteFile(parts[0]) is var error and not 0 and not NotFound)
        {
            LogFailed(Log, "deleting", parts[0], "errno " + error.ToString(CultureInfo.InvariantCulture));   // the sweep tries again
        }
    }

    // why: no link is listed or followed: a Mac plan puts links to the owner's folders in here
    private bool HoldsOnlyOwnFiles(string login)
    {
        try
        {
            var everything = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                AttributesToSkip = FileAttributes.ReparsePoint,
                IgnoreInaccessible = false,
            };
            return Directory.EnumerateFiles(login, "*", everything).All(file => _ownFiles.Contains(Path.GetFileName(file), StringComparer.Ordinal));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogFailed(Log, "listing", "login", e.GetType().Name);
            return false;
        }
    }

    // Removes what the folder holds. Names come from the path; each delete goes to the opened folder, a link is removed and never entered.
    private bool TryEmpty(OpenedFolder folder, string path)
    {
        try
        {
            var emptied = true;
            var listing = new EnumerationOptions { AttributesToSkip = FileAttributes.None, IgnoreInaccessible = false };
            foreach (var entry in new DirectoryInfo(path).EnumerateFileSystemInfos("*", listing))
            {
                if (entry is DirectoryInfo { LinkTarget: null })
                {
                    emptied &= TryRemoveFolder(folder, entry.Name, entry.FullName);
                }
                else
                {
                    emptied &= folder.DeleteFile(entry.Name) == 0;
                }
            }

            return emptied;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogFailed(Log, "removing", "login", e.GetType().Name);
            return false;
        }
    }

    private bool TryRemoveFolder(OpenedFolder parent, string name, string path)
    {
        using var child = parent.Child(name);
        return child is not null && TryEmpty(child, path) && parent.DeleteFolder(name) == 0;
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

    [LoggerMessage(Level = LogLevel.Error, Message = "A sign-in copy was left in place: {Reason}")]
    private static partial void LogSkipped(ILogger logger, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cleaning up a sign-in copy: {Step} '{Name}' failed with {Error}")]
    private static partial void LogFailed(ILogger logger, string step, string name, string error);
}
