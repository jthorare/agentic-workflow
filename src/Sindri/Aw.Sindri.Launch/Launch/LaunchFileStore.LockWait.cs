using System.Globalization;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Infrastructure.Launch;

internal sealed partial class LaunchFileStore
{
    public LaunchLockWait? LockWait(LaunchId launch) => OwnLockWait(launch) ?? SlotWait(launch);

    // why: a build the agent starts with a plain 'heavy' writes no file of the launch; 'heavy' records it by folder, and the
    //      launch's worktree is that folder (#6437). The writer of that record is checked to be alive, so it counts as seen now.
    private LaunchLockWait? SlotWait(LaunchId launch) =>
        waits is not null && SessionNote(launch) is { Worktree.Length: > 0 } note && waits.WaitingSince(note.Worktree) is { } since
            ? new LaunchLockWait("heavy-job", since, (clock ?? TimeProvider.System).GetUtcNow())
            : null;

    // why: the session writes this file, so only the two lock names and a plain epoch are read; anything else is no wait.
    private LaunchLockWait? OwnLockWait(LaunchId launch)
    {
        var path = Path.Combine(options.LaunchesDirectory, LaunchFiles.LockWaitName(launch));
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists || file.LinkTarget is not null || file.Length is 0 or > 64)
            {
                return null;
            }

            return File.ReadAllText(path).Trim().Split(' ') is [var since, ("qa-stack" or "heavy-job") and var held]
                && long.TryParse(since, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) && seconds is > 0 and < 100_000_000_000
                ? new LaunchLockWait(held, DateTimeOffset.FromUnixTimeSeconds(seconds), new DateTimeOffset(file.LastWriteTimeUtc))
                : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
