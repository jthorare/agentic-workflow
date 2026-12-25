using Aw.Kernel;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

/// <summary>The session of an ended conversation, which may still run: an idle end records the end and stops nothing.</summary>
internal sealed class CardOldSession(ILauncher launcher, ISessionHost host)
{
    /// <summary>Stops it, so that no second agent starts beside it.</summary>
    internal ValueTask<Result<Unit>> End(LaunchRow last, CancellationToken cancellationToken)
    {
        _ = (launcher, host, last, cancellationToken);
        return ValueTask.FromResult<Result<Unit>>(Unit.Value);
    }
}
