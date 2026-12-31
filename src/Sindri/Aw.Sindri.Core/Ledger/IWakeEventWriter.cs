using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Ledger;

/// <summary>Append a delivered reply or a stopped agent under the control plane lease, without a reply attempt.</summary>
public interface IWakeEventWriter
{
    /// <summary>Record a delivery once per card and request.</summary>
    public ValueTask<Result<Unit>> Record(DeliveredReply delivery, CancellationToken cancellationToken);

    /// <summary>Record a stop once per card and launch.</summary>
    public ValueTask<Result<Unit>> RecordStop(BoardCardId card, string launch, string run, CancellationToken cancellationToken);
}
