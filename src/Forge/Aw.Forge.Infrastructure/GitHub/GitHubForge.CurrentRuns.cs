using System.Collections.Frozen;
using System.Text.Json;
using Aw.Forge.Core.Refs;

namespace Aw.Forge.Infrastructure.GitHub;

/// <summary>Which of several runs of one check on a head counts (#6883): the newest. Every reader of a head's check runs gets them through here, so no caller decides it again.</summary>
internal sealed partial class GitHubForge
{
    // The conclusions that replace an older run's; empty is a run that hasn't finished.
    private static readonly FrozenSet<string> _decided = new[] { "success", "failure", "timed_out", "startup_failure", "action_required", "" }.ToFrozenSet(StringComparer.Ordinal);

    // why: GitHub may write a run's annotations a moment after it ended
    private static readonly TimeSpan _annotationsSettle = TimeSpan.FromMinutes(2);

    private readonly RunAnswers _timedOut = new(bound: 500);

    // The runs without each red, cancelled or unfinished one that a newer run of the same check replaced. Only a run that succeeded, failed or is unfinished replaces one.
    // why: GitHub's own 'latest' filter works inside one check suite, and a workflow that starts twice on a head has two. A job of another workflow, or of the same one started by another event, may have the same name, and its green must not hide this one's red,
    // so the workflows are read, and only when there is something to replace. Without them (a token that can't read Actions) every run counts.
    private static async ValueTask<IReadOnlyList<JsonElement>> Current(GitHubApi api, ForgeRef pull, string sha, IReadOnlyList<JsonElement> runs, CancellationToken cancellationToken)
    {
        if (!runs.Any(r => runs.Any(newer => MayReplace(newer, r))))
        {
            return runs;
        }

        var pages = await api.Pages(pull.Host, $"{RepoPath(pull)}/actions/runs?head_sha={Uri.EscapeDataString(sha)}&per_page=100", MaxCheckPages, _ => false, cancellationToken).ConfigureAwait(false);
        if (pages.IsError)
        {
            return runs;
        }

        var workflows = new Dictionary<long, (long Id, string Event)>();
        foreach (var run in pages.Value.Replies.SelectMany(static r => (r.Body.At("workflow_runs") ?? default).Items()))
        {
            workflows[run.Long("check_suite_id")] = (run.Long("workflow_id"), run.Str("event"));
        }

        return [.. runs.Where(r => !runs.Any(newer => MayReplace(newer, r) && workflows.TryGetValue(Suite(newer), out var workflow) && workflows.TryGetValue(Suite(r), out var its) && workflow == its))];
    }

    private static bool MayReplace(JsonElement newer, JsonElement older) =>
        newer.Long("id") > older.Long("id")
        && older.Str("conclusion") is not ("success" or "neutral" or "skipped")
        && _decided.Contains(newer.Str("conclusion"))   // why: any other run (skipped, neutral, cancelled, stale) proved nothing, so a failure before it still stands; an unfinished run has no conclusion and will decide
        && Suite(newer) != Suite(older)
        && newer.Str("name") == older.Str("name")
        && newer.Str("app", "slug") == older.Str("app", "slug");

    private static long Suite(JsonElement run) => run.At("check_suite")?.Long("id") ?? 0;

    // The ids of the cancelled runs that ran past their 'timeout-minutes'.
    // why: GitHub reports the same 'cancelled' for a job that hung and for a run that somebody stopped; only the annotations tell them apart (#5978). Notes that can't be read leave the run cancelled, which is never a pass.
    private async ValueTask<HashSet<long>> TimedOut(ForgeRef pull, IReadOnlyList<JsonElement> runs, CancellationToken cancellationToken)
    {
        var found = new HashSet<long>();
        foreach (var run in runs.Where(static r => r.Str("conclusion") == "cancelled"))
        {
            if (_timedOut.Of(run.Long("id")) ?? await AskTimedOut(pull, run, cancellationToken).ConfigureAwait(false))
            {
                _ = found.Add(run.Long("id"));
            }
        }

        return found;
    }

    // why: every read of a pull request's checks comes through here and each request counts against GitHub's hourly limit, so an answer is kept. A refused request is no answer, and neither is a "no" right after the run ended.
    private async ValueTask<bool> AskTimedOut(ForgeRef pull, JsonElement run, CancellationToken cancellationToken)
    {
        var id = run.Long("id");
        var notes = await _api.All(pull.Host, Inv.S($"{RepoPath(pull)}/check-runs/{id}/annotations"), cancellationToken).ConfigureAwait(false);
        if (notes.IsError)
        {
            return false;
        }

        var timedOut = notes.Value.Any(static n => n.Str("message").Contains("exceeded the maximum execution time", StringComparison.OrdinalIgnoreCase));
        var endedJustNow = _clock.GetUtcNow() - run.Time("completed_at") < _annotationsSettle;
        if (timedOut || !endedJustNow)
        {
            _timedOut.Keep(id, timedOut);
        }

        return timedOut;
    }
}
