using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Sandbox;

namespace Aw.Sindri.Host.Sandbox;

/// <summary>
/// A repo's learn-mode history, read from the ledger (sandbox spec §3.6, Q13): never views.db, whose projector may lag, so the plan builder closes the window on what was recorded.
/// 'launch.started' names an item, not a repo, so the repo's items come first from 'item.created'; the runs are then the repo's 'launch.started' rows whose sandbox summary ran in
/// learn mode. The window ends at the latest 'sandbox.learn-ended' for the repo or for every repo.
/// </summary>
/// <param name="ledger">The ledger, read-only.</param>
/// <param name="events">Reads a payload.</param>
internal sealed class LedgerLearnHistoryAdapter(ILedgerReader ledger, EventFactory events) : ILearnHistory
{
    /// <summary>What an unreadable ledger reads as: a window that cannot be proven open is closed (the run cap is spent), never an empty history that would open it.</summary>
    private static readonly LearnHistory _unreadable = new(FirstLearnRun: null, LearnRuns: int.MaxValue, EndedAt: null);

    public async ValueTask<LearnHistory> Read(string repo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(repo);
        var created = await LedgerRows.Read<ItemCreated>(ledger, events, EventTypes.ItemCreated, cancellationToken).ConfigureAwait(false);
        var ended = await LedgerRows.Read<SandboxLearnEnded>(ledger, events, EventTypes.SandboxLearnEnded, cancellationToken).ConfigureAwait(false);
        var started = await LedgerRows.Of(ledger, EventTypes.LaunchStarted, cancellationToken).ConfigureAwait(false);
        if (created.IsError || started.IsError || ended.IsError)
        {
            return _unreadable;
        }

        return History(repo, created.Value, ended.Value, started.Value);
    }

    private LearnHistory History(string repo, List<ItemCreated> created, List<SandboxLearnEnded> ended, List<LedgerEvent> started)
    {
        var items = created.Where(p => string.Equals(p.Repo?.Value, repo, StringComparison.Ordinal))
            .Select(static p => p.Item).ToHashSet();
        var ends = ended.Where(p => p.Repo is null || string.Equals(p.Repo.Value.Value, repo, StringComparison.Ordinal))
            .Select(static p => (DateTimeOffset?)p.At);
        DateTimeOffset? first = null;
        var count = 0;
        foreach (var row in started)
        {
            var payload = events.Payload<LaunchStarted>(row);
            if (payload.IsError)
            {
                return _unreadable;
            }

            if (items.Contains(payload.Value.Item) && payload.Value.Sandbox?.NetworkMode == NetworkMode.Learn)
            {
                count++;
                if (first is null || row.Envelope.OccurredAt < first)
                {
                    first = row.Envelope.OccurredAt;
                }
            }
        }

        return new LearnHistory(first, count, ends.Max());
    }
}
