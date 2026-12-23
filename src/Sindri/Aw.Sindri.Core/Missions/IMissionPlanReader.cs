using Aw.Kernel;

namespace Aw.Sindri.Core.Missions;

/// <summary>Reads the three plan files.</summary>
public interface IMissionPlanReader
{
    /// <summary>Parses the files and runs the packet rules on the stage list.</summary>
    /// <param name="planFiles">Packet-relative path to text.</param>
    /// <param name="repoFiles">The repo's files at the base commit.</param>
    /// <param name="sharedFiles">The profile's shared append-only globs.</param>
    /// <returns>What the files say, or SND-MISSION-015 for a missing or unreadable file.</returns>
    public Result<ReadPacket> Read(IReadOnlyDictionary<string, string> planFiles, IReadOnlyList<string> repoFiles, IReadOnlyList<string> sharedFiles);
}
