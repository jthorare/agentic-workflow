using System.Globalization;
using System.Text;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

// The files of a session's wait for background work of its own (issue 6245): since when, and the line written about it.
internal sealed partial class LaunchFileStore
{
    public DateTimeOffset? BackgroundSince(LaunchId launch) => MarkAt(LaunchFiles.BackgroundSinceName(launch));

    public DateTimeOffset? ToolRunningSince(LaunchId launch) => MarkAt(LaunchFiles.ToolRunningName(launch));

    public long? WaitingNoted(LaunchId launch)
    {
        try
        {
            var path = Path.Combine(options.LaunchesDirectory, LaunchFiles.WaitingNotedName(launch));
            return File.Exists(path) && long.TryParse(File.ReadAllText(path), NumberStyles.None, CultureInfo.InvariantCulture, out var sequence) ? sequence : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void MarkWaitingNoted(LaunchId launch, long? sequence)
    {
        var path = Path.Combine(options.LaunchesDirectory, LaunchFiles.WaitingNotedName(launch));
        try
        {
            if (sequence is { } noted)
            {
                OwnerOnly.EnsureDirectory(options.LaunchesDirectory);
                OwnerOnly.WriteAtomically(path, Encoding.UTF8.GetBytes(noted.ToString(CultureInfo.InvariantCulture)));
            }
            else
            {
                _ = OwnerOnly.TryDelete(path);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // boundary: without the note the next sweep asks the ledger again, which keeps the first line
        }
    }
}
