using Aw.Kernel;
using Aw.Sindri.Core.DigestPlans;
using Aw.Sindri.Core.Digests;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.DeliverDigest;

/// <summary>What a digest is made from (issue 5255): the last record and the run outcomes since it from the ledger, and what waits on the owner from the Home and needs-you views.</summary>
/// <param name="ledger">The ledger.</param>
/// <param name="events">Reads the payloads.</param>
/// <param name="views">The Home, needs-you, and workflow-run views.</param>
internal sealed class DigestReads(ILedgerReader ledger, EventFactory events, IViewReader views)
{
    private const int Page = 500;

    private static readonly LedgerFilter _runs = new(TypeFilter.Parse($"{EventTypes.ServiceRan},{EventTypes.WorkflowRunFinished}").Value, Item: null);

    /// <summary>The newest digest record, or null when the digest was never on.</summary>
    internal async ValueTask<Result<DigestRecord?>> Last(CancellationToken cancellationToken)
    {
        var found = await ledger.LatestByKeyPrefix(DigestRecord.KeyPrefix, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        if (found.Value is not { } recorded)
        {
            return Results.Success<DigestRecord?>(value: null);
        }

        var read = events.Payload<DigestRecord>(recorded);
        return read.IsError ? read.Error : Results.Success<DigestRecord?>(read.Value);
    }

    /// <summary>What failed and recovered after <paramref name="last"/>, up to and including <paramref name="cursor"/>.</summary>
    internal async ValueTask<Result<DigestRuns>> Runs(DigestRecord last, long cursor, CancellationToken cancellationToken)
    {
        var runs = new DigestRuns(last.Failing, last.Recovered);
        Dictionary<string, string>? triggers = null;
        var at = last.Cursor;
        while (at < cursor)
        {
            var scan = await ledger.Scan(at, Page, _runs, cancellationToken).ConfigureAwait(false);
            if (scan.IsError)
            {
                return scan.Error;
            }

            foreach (var recorded in scan.Value.Events.Where(e => e.Sequence <= cursor))
            {
                var outcome = await Outcome(recorded, triggers, cancellationToken).ConfigureAwait(false);
                if (outcome.IsError)
                {
                    return outcome.Error;
                }

                triggers = outcome.Value.Triggers;
                if (outcome.Value.Outcome is { } ended)
                {
                    runs.Add(ended);
                }
            }

            if (scan.Value.ScannedTo <= at)
            {
                break;   // why: the ledger ends before the cursor (a restored copy); there is nothing more to read
            }

            at = scan.Value.ScannedTo;
        }

        return runs;
    }

    /// <summary>What waits on the owner now.</summary>
    internal async ValueTask<Result<IReadOnlyList<DigestOpen>>> Open(CancellationToken cancellationToken)
    {
        var rows = await views.List<HomeRow>(ViewNames.HomeRows, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        var listed = await views.List<NeedsYouRowRecord>(ViewNames.NeedsYou, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        IReadOnlyList<HomeRow> waiting = [.. rows.Value.Where(static r => r.State is HomeState.Open or HomeState.Snoozed)];
        return Results.Success(DigestOpens.Of(waiting, [.. listed.Value.Select(static r => r.Row)]));
    }

    // How a service's run or a scheduled live run ended; null for any other run, and for a test run, which did no real work.
    private async ValueTask<Result<(DigestOutcome? Outcome, Dictionary<string, string>? Triggers)>> Outcome(LedgerEvent recorded, Dictionary<string, string>? triggers, CancellationToken cancellationToken)
    {
        if (string.Equals(recorded.Envelope.Type, EventTypes.ServiceRan, StringComparison.Ordinal))
        {
            var ran = events.Payload<ServiceRan>(recorded);
            return ran.IsError ? ran.Error : Results.Success<(DigestOutcome?, Dictionary<string, string>?)>((DigestOutcome.OfService(ran.Value.Service, ran.Value.Outcome == ServiceOutcome.Ok, recorded.Envelope.OccurredAt), triggers));
        }

        var finished = events.Payload<WorkflowRunFinishedPayload>(recorded);
        if (finished.IsError)
        {
            return finished.Error;
        }

        if (string.Equals(finished.Value.Mode, WorkflowRunMode.Test, StringComparison.Ordinal))
        {
            return Results.Success<(DigestOutcome?, Dictionary<string, string>?)>((null, triggers));
        }

        // why: the finished event does not say what started the run; load the workflow-runs view once per digest pass instead of one SQLite session per event
        if (triggers is null)
        {
            var listed = await views.List<WorkflowRunRow>(ViewNames.WorkflowRuns, cancellationToken).ConfigureAwait(false);
            if (listed.IsError)
            {
                return listed.Error;
            }

            triggers = new Dictionary<string, string>(listed.Value.Count, StringComparer.Ordinal);
            foreach (var row in listed.Value)
            {
                triggers[row.Id.Value] = row.Trigger;
            }
        }

        var run = finished.Value.RunId;
        var trigger = triggers.GetValueOrDefault(run.Value);
        return Results.Success<(DigestOutcome?, Dictionary<string, string>?)>((DigestOutcome.OfRun(run, trigger, string.Equals(finished.Value.Status, "succeeded", StringComparison.Ordinal), recorded.Envelope.OccurredAt), triggers));
    }
}
