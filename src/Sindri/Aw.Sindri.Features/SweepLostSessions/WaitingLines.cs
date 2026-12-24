using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Features.SweepLostSessions;

/// <summary>Not written yet (issue 6245).</summary>
internal sealed class WaitingLines(ILaunchViews launches, IWorkflowRunStore runs, IdleReads reads, StepTakeovers takeovers, ILedgerStore ledger, HeldLease held, EventFactory events)
{
    internal object[] Parts() => [launches, runs, reads, takeovers, ledger, held, events];
}
