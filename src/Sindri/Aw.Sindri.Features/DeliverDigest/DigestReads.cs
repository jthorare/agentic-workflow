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
/// <param name="home">The Home rows.</param>
/// <param name="views">The needs-you rows, and what started each workflow run.</param>
internal sealed class DigestReads(ILedgerReader ledger, EventFactory events, IHomeViewReader home, IViewReader views)
{
    private const int Page = 500;

    // why: a Home cursor that vanished between pages starts at the top again, so the walk is capped instead of trusted to end (as HomeHeldRows)
    private const int MaxHomePages = 50;

    private static readonly HomeState[] _waiting = [HomeState.Open, HomeState.Snoozed];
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
                var outcome = await Outcome(recorded, cancellationToken).ConfigureAwait(false);
                if (outcome.IsError)
                {
                    return outcome.Error;
                }

                if (outcome.Value is { } ended)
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
        var rows = await HomeRows(cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        var listed = await views.List<NeedsYouRowRecord>(ViewNames.NeedsYou, cancellationToken).ConfigureAwait(false);
        return listed.IsError ? listed.Error : Results.Success(DigestOpens.Of(rows.Value, [.. listed.Value.Select(static r => r.Row)]));
    }

    private async ValueTask<Result<List<HomeRow>>> HomeRows(CancellationToken cancellationToken)
    {
        var found = new Dictionary<string, HomeRow>(StringComparer.Ordinal);
        string? after = null;
        for (var page = 0; page < MaxHomePages; page++)
        {
            var read = await home.List(new HomeQuery(Group: null, _waiting, after, HomePaging.MaxLimit), cancellationToken).ConfigureAwait(false);
            if (read.IsError)
            {
                return read.Error;
            }

            foreach (var row in read.Value.Rows)
            {
                found[row.Id.Value] = row;
            }

            if (read.Value.Cursor is not { } next)
            {
                break;
            }

            after = next;
        }

        return found.Values.ToList();
    }

    // How a service's run or a scheduled live run ended; null for any other run, and for a test run, which did no real work.
    private async ValueTask<Result<DigestOutcome?>> Outcome(LedgerEvent recorded, CancellationToken cancellationToken)
    {
        if (string.Equals(recorded.Envelope.Type, EventTypes.ServiceRan, StringComparison.Ordinal))
        {
            var ran = events.Payload<ServiceRan>(recorded);
            return ran.IsError ? ran.Error : Results.Success<DigestOutcome?>(DigestOutcome.OfService(ran.Value.Service, ran.Value.Outcome == ServiceOutcome.Ok, recorded.Envelope.OccurredAt));
        }

        var finished = events.Payload<WorkflowRunFinishedPayload>(recorded);
        if (finished.IsError)
        {
            return finished.Error;
        }

        if (string.Equals(finished.Value.Mode, WorkflowRunMode.Test, StringComparison.Ordinal))
        {
            return Results.Success<DigestOutcome?>(value: null);
        }

        // why: the finished event does not say what started the run; the view does, for old runs too, since it is folded from 'workflow.run.started'
        var run = finished.Value.RunId;
        var row = await views.Get<WorkflowRunRow>(ViewNames.WorkflowRuns, run.Value, cancellationToken).ConfigureAwait(false);
        return row.IsError
            ? row.Error
            : Results.Success(DigestOutcome.OfRun(run, row.Value?.Trigger, string.Equals(finished.Value.Status, "succeeded", StringComparison.Ordinal), recorded.Envelope.OccurredAt));
    }
}
