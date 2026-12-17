using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.GetDigest;

/// <summary>Reads the newest delivered digest from the ledger.</summary>
internal sealed class GetDigestService : IService<GetDigestRequest, GetDigestResponse>
{
    public GetDigestService(IApprovedProfile profiles, ILedgerReader ledger, EventFactory events, ICallerContextAccessor callers, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(ledger);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(callers);
        ArgumentNullException.ThrowIfNull(clock);
    }

    public ValueTask<Result<GetDigestResponse>> Handle(GetDigestRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
}
