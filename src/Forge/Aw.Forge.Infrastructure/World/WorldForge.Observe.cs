using Aw.Forge.Core.Pulls;
using Aw.Forge.Core.Refs;
using Aw.Kernel;

namespace Aw.Forge.Infrastructure.World;

internal partial class WorldForge
{
    public ValueTask<Result<PullObservation>> Observe(ForgeRef pull, CancellationToken cancellationToken) =>
        throw new NotSupportedException("red: world observation");

    public Result<Unit> SeedObservation(SeedObservationRequest request) =>
        throw new NotSupportedException("red: world observation seed");
}
