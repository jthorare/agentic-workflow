using System.Globalization;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Infrastructure.Launch;

internal sealed partial class LaunchFileStore
{
    // why: the session writes this file, so only the two lock names and a plain epoch are read; anything else is no wait.
    public LaunchLockWait? LockWait(LaunchId launch)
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
