using Aw.Kernel;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Infrastructure.Build;

/// <summary>IInstalledBinaries over $AW_STATE_DIR/bin/cs/current/inputs: one &lt;name&gt;.rev per binary, and its &lt;name&gt;.paths when the install wrote one.</summary>
/// <param name="inputs">The build's inputs directory.</param>
internal sealed class DirectoryInstalledBinaries(string inputs) : IInstalledBinaries
{
    /// <inheritdoc />
    public ValueTask<Result<IReadOnlyList<InstalledBinary>>> Read(CancellationToken cancellationToken)
    {
        _ = inputs;
        throw new NotSupportedException();
    }
}
