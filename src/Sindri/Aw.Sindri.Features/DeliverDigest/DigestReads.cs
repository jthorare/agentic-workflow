using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.DeliverDigest;

/// <summary>What a digest is made from (issue 5255).</summary>
internal sealed class DigestReads
{
    public DigestReads(ILedgerReader ledger, EventFactory events, IHomeViewReader home, IViewReader views)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(home);
        ArgumentNullException.ThrowIfNull(views);
    }
}
