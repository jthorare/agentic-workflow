using Aw.Kernel;

namespace Aw.Sindri.Core.PublicText;

/// <summary>Rule 4's names, read live from this computer (port). They are held in memory, never written and never printed.</summary>
public interface IPrivateNamesSource
{
    /// <summary>Reads the names from the profile, the Linear lookup tables, the git remotes and the computer.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The names, or SND-PUBLIC-001 when a source that must be there is missing or empty.</returns>
    public ValueTask<Result<PrivateNames>> Read(CancellationToken cancellationToken);
}
