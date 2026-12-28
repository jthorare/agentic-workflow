using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Tests.Graph.Blocks;

/// <summary>One device's lookup: still paired, no longer paired, or a read that fails (null).</summary>
/// <param name="live">What the lookup finds.</param>
internal sealed class PairedPhone(bool? live) : IOwnerDevices
{
    internal const string Actor = "remote:dev_0123456789abcdef0123456789abcdef";

    public ValueTask<Result<string?>> LiveName(DeviceId device, CancellationToken cancellationToken) => ValueTask.FromResult(live switch
    {
        true => "kitchen phone",
        false => (Result<string?>)(string?)null,
        null => SindriErrors.LedgerUnavailable.With("the ledger can't be read"),
    });
}
