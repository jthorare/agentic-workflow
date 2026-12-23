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
        var before = PollJson.Text(PollJson.Member(pull, "number")) is { } number ? walk.Before(number) : null;
        if (string.Equals(before, settled, StringComparison.Ordinal) || string.Equals(before, head + ":" + Red, StringComparison.Ordinal))
        {
            return new Step(before, Event: null, Limited: null);
        }

        var read = await TimedOut(walk, runs, cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value.Limited is not null)
        {
            return read.IsError ? read.Error : new Step(State: null, Event: null, read.Value.Limited);
        }

        return read.Value.Runs.Count > 0
            ? Finished(walk, pull, runs, Red, read.Value.Runs)
            : new Step(EndedJustNow(walk, runs) ? head + ":" + Pending : settled, Event: null, Limited: null);
    }

    // The cancelled runs whose annotations name the time limit.
    private async ValueTask<Result<TimedOutRuns>> TimedOut(Walk walk, List<JsonElement> runs, CancellationToken cancellationToken)
    {
        var found = new List<JsonElement>();
        foreach (var run in runs.Where(IsCancelled))
        {
            var url = string.Create(CultureInfo.InvariantCulture, $"{walk.Root}/check-runs/{RunId(run)}/annotations?per_page=100");
            var notes = await Get(walk.Connection, url, cancellationToken).ConfigureAwait(false);
            if (notes.IsError || notes.Value.Limited is not null)
            {
                return notes.IsError ? notes.Error : new TimedOutRuns([], notes.Value.Limited);
            }

            if (SaysTimedOut(notes.Value.Body))
            {
                found.Add(run);
            }
        }

        return new TimedOutRuns(found, Limited: null);
    }

    private static bool EndedJustNow(Walk walk, List<JsonElement> runs) =>
        runs.Max(static r => PollJson.Time(PollJson.Text(PollJson.Member(r, "completed_at")))) is { } ended && walk.Now - ended < _annotationsSettle;

    private static bool SaysTimedOut(JsonElement notes) =>
        notes.ValueKind == JsonValueKind.Array
        && notes.EnumerateArray().Any(static n => PollJson.Text(PollJson.Member(n, "message"))?.Contains(TimedOutNote, StringComparison.OrdinalIgnoreCase) == true);

    private sealed record TimedOutRuns(List<JsonElement> Runs, PollerAnswer? Limited);
}
