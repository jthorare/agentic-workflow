using Aw.Kernel;

namespace Aw.Meta.Core.Ports;

/// <summary>Reads what the installed C# build was made from, for health's drift line (issue #4249).</summary>
public interface IInstalledBinaries
{
    /// <summary>Reads every binary the current build recorded.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The binaries, ordered by name; empty when no build is installed; an error when the record can't be read.</returns>
    public ValueTask<Result<IReadOnlyList<InstalledBinary>>> Read(CancellationToken cancellationToken);
}
