using Aw.Kernel;

namespace Aw.Meta.Core.Ports;

/// <summary>Where the host's live processes are: their working directories and open files.</summary>
public interface IProcessLocations
{
    /// <summary>Lists every process this user can inspect with the paths it holds inside the directories asked about; paths elsewhere may be left out, so a scan of a busy machine stays small. A process that exits mid-scan is skipped; a scan that cannot run at all is an error, so a caller can fail closed.</summary>
    /// <param name="directories">The directories the caller asks about: normalized absolute paths, links resolved.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The processes, or AW-META-010.</returns>
    public ValueTask<Result<IReadOnlyList<ProcessLocation>>> Locations(IReadOnlyList<string> directories, CancellationToken cancellationToken);

    /// <summary>Whether this scanner can match what it lists to a directory. When it can't, finding nobody there means nothing, so the caller keeps the tree.</summary>
    /// <param name="directory">The directory: a normalized absolute path.</param>
    /// <returns>True when a process inside it would be seen.</returns>
    public bool CanTell(string directory);
}
