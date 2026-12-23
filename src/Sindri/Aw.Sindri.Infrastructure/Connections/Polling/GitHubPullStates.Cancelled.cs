using System.Globalization;
using System.Text.Json;
using Aw.Kernel;

namespace Aw.Sindri.Infrastructure.Connections.Polling;

/// <summary>
/// The heads whose only trouble is a cancelled run that nothing replaced (#5978). GitHub cancels a job that runs past its 'timeout-minutes' and reports the same 'cancelled' as for a run a person
/// stopped; only the check run's annotations tell them apart. A timed-out job is red. Any other cancelled run leaves the head neither red nor green.
/// </summary>
internal sealed partial class GitHubPullStates
{
    private const string Red = "red";
    private const string Cancelled = "cancelled";
    private const string TimedOutNote = "exceeded the maximum execution time";

    // why: how long after the last run ended its annotations are read again, in case GitHub writes them a moment later
    private static readonly TimeSpan _annotationsSettle = TimeSpan.FromMinutes(2);

    private async ValueTask<Result<Step>> Stopped(Walk walk, JsonElement pull, string head, List<JsonElement> runs, CancellationToken cancellationToken)
    {
        // why: a poll comes every 30 seconds, so a head whose annotations were read keeps its answer until a new run starts
        var settled = string.Create(CultureInfo.InvariantCulture, $"{head}:{Cancelled}:{runs.Max(RunId)}");
        var superseded = settled + ":green";
        var before = PollJson.Text(PollJson.Member(pull, "number")) is { } number ? walk.Before(number) : null;
        if (string.Equals(before, settled, StringComparison.Ordinal) || string.Equals(before, superseded, StringComparison.Ordinal)
            || string.Equals(before, head + ":" + Red, StringComparison.Ordinal))
        {
            return new Step(before, Event: null, Limited: null);
        }

        var read = await TimedOut(walk, runs, cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value.Limited is not null)
        {
            return read.IsError ? read.Error : new Step(State: null, Event: null, read.Value.Limited);
        }

        if (read.Value.Runs.Count > 0)
        {
            return Finished(walk, pull, runs, Red, read.Value.Runs);
        }

        return read.Value.AllSuperseded
            ? Finished(walk, pull, runs, "green", []) with { State = superseded }
            : new Step(EndedJustNow(walk, runs) ? head + ":" + Pending : settled, Event: null, Limited: null);
    }

    // The cancelled runs whose annotations name the time limit.
    private async ValueTask<Result<TimedOutRuns>> TimedOut(Walk walk, List<JsonElement> runs, CancellationToken cancellationToken)
    {
        var found = new List<JsonElement>();
        var allSuperseded = true;
        foreach (var run in runs.Where(IsCancelled))
        {
            var url = string.Create(CultureInfo.InvariantCulture, $"{walk.Root}/check-runs/{RunId(run)}/annotations?per_page=100");
            var notes = await Get(walk.Connection, url, cancellationToken).ConfigureAwait(false);
            if (notes.IsError || notes.Value.Limited is not null)
            {
                return notes.IsError ? notes.Error : new TimedOutRuns([], notes.Value.Limited, AllSuperseded: false);
            }

            if (HasNote(notes.Value.Body, TimedOutNote))
            {
                found.Add(run);
            }
            else
            {
                // why: a concurrency cancellation and its replacement can be in different suites (PR 5569)
                allSuperseded &= HasNote(notes.Value.Body, "Canceling since a higher priority waiting request")
                    && Check(run) is { } old && runs.Exists(r => RunId(r) > RunId(run) && Check(r) is { } next && (next.App, next.Name) == (old.App, old.Name));
            }
        }

        return new TimedOutRuns(found, Limited: null, allSuperseded);
    }

    private static bool EndedJustNow(Walk walk, List<JsonElement> runs) =>
        runs.Max(static r => PollJson.Time(PollJson.Text(PollJson.Member(r, "completed_at")))) is { } ended && walk.Now - ended < _annotationsSettle;

    private static bool HasNote(JsonElement notes, string text) =>
        notes.ValueKind == JsonValueKind.Array
        && notes.EnumerateArray().Any(n => PollJson.Text(PollJson.Member(n, "message"))?.Contains(text, StringComparison.OrdinalIgnoreCase) == true);

    private sealed record TimedOutRuns(List<JsonElement> Runs, PollerAnswer? Limited, bool AllSuperseded);
}
