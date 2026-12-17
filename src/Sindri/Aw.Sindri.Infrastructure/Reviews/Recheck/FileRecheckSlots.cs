using Aw.Kernel;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Reviews.Recheck;

namespace Aw.Sindri.Infrastructure.Reviews.Recheck;

/// <summary>The recheck slots as owner-only JSON files under the Sindri home, one per key (issue 5222, PR 14).</summary>
internal sealed class FileRecheckSlots(ISindriHome home) : IRecheckSlots
{
    public ValueTask<Result<RecheckSlot>> Read(RecheckKey key, CancellationToken cancellationToken) => throw new NotSupportedException($"red: read under {home.Path}");

    public ValueTask<Result<bool>> Replace(RecheckSlot expected, RecheckSlot next, CancellationToken cancellationToken) => throw new NotSupportedException("red: replace");
}
