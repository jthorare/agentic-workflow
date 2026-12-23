using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Mate;

/// <summary>Tells which observed agent session is the Mate, by where it runs: the Mate's Rex block, or its tmux session on Sindri's own server.</summary>
/// <param name="snapshot">The observed sessions.</param>
/// <param name="clock">Spaces out the questions to Rex.</param>
/// <param name="rex">Knows the Mate's Rex block.</param>
internal sealed class MateSeats(ISessionSnapshot snapshot, TimeProvider clock, IMateRexHost? rex = null)
{
    internal ValueTask<MateSeat?> Now(CancellationToken cancellationToken) => throw new NotSupportedException($"{snapshot} {clock} {rex}");

    internal ValueTask<MateSeat?> Fresh(CancellationToken cancellationToken) => throw new NotSupportedException($"{snapshot} {clock} {rex}");
}
