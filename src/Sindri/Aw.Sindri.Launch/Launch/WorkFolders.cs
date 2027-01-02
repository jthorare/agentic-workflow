using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary><see cref="IWorkFolders"/> by the real path, every link resolved.</summary>
internal sealed class WorkFolders : IWorkFolders
{
    /// <inheritdoc />
    public bool Same(string left, string right) =>
        Path.IsPathFullyQualified(left) && Path.IsPathFullyQualified(right) && string.Equals(RealPath.Normal(left), RealPath.Normal(right), StringComparison.Ordinal);
}
