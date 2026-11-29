using Aw.Meta.Core;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Features.Health;

/// <summary>Compares the installed C# binaries and aw-meta itself with origin/main in the toolkit checkout (issue #4249).</summary>
/// <param name="runner">Runs git.</param>
/// <param name="binaries">What the installed build was made from.</param>
/// <param name="build">aw-meta's own stamp.</param>
/// <param name="values">Keeps each verdict, so a repeated health run doesn't run git again.</param>
/// <param name="paths">Names the toolkit checkout.</param>
internal sealed class BinaryStaleCheck(ICommandRunner runner, IInstalledBinaries binaries, IBuildInfo build, IKeyValueStore values, MetaPaths paths)
{
    /// <summary>The line naming each stale or unknown binary.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The line, or null when every binary is current or there is no checkout to compare with.</returns>
    internal ValueTask<string?> Warning(CancellationToken cancellationToken)
    {
        _ = (runner, binaries, build, values, paths, cancellationToken);
        throw new NotSupportedException();
    }
}
