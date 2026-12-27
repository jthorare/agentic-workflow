using System.Text.Json;
using Aw.Forge.Core.Refs;

namespace Aw.Forge.Infrastructure.GitHub;

/// <summary>Which of several runs of one check on a head counts (#6883): the newest. Every reader of a head's check runs gets them through here, so no caller decides it again.</summary>
internal sealed partial class GitHubForge
{
    // The runs without each red, cancelled or unfinished one that a newer run of the same check replaced. Only a run that succeeded, failed or is unfinished replaces one.
    // why: GitHub's own 'latest' filter works inside one check suite, and a workflow that starts twice on a head has two. A job of another workflow may have the same name, and its green must not hide this one's red,
    // so the workflows are read, and only when there is something to replace. Without them (a token that can't read Actions) every run counts.
    private async ValueTask<IReadOnlyList<JsonElement>> Current(ForgeRef pull, string sha, IReadOnlyList<JsonElement> runs, CancellationToken cancellationToken)
    {
        if (!runs.Any(r => runs.Any(newer => MayReplace(newer, r))))
        {
            return runs;
        }

        var pages = await _api.Pages(pull.Host, $"{RepoPath(pull)}/actions/runs?head_sha={Uri.EscapeDataString(sha)}&per_page=100", MaxCheckPages, _ => false, cancellationToken).ConfigureAwait(false);
        if (pages.IsError)
        {
            return runs;
        }

        var workflows = new Dictionary<long, long>();
        foreach (var run in pages.Value.Replies.SelectMany(static r => (r.Body.At("workflow_runs") ?? default).Items()))
        {
            workflows[run.Long("check_suite_id")] = run.Long("workflow_id");
        }

        return [.. runs.Where(r => !runs.Any(newer => MayReplace(newer, r) && workflows.TryGetValue(Suite(newer), out var workflow) && workflows.TryGetValue(Suite(r), out var its) && workflow == its))];
    }

    private static bool MayReplace(JsonElement newer, JsonElement older) =>
        newer.Long("id") > older.Long("id")
        && older.Str("conclusion") is not ("success" or "neutral" or "skipped")
        && newer.Str("conclusion") is not ("cancelled" or "neutral" or "skipped")   // why: such a run proved nothing, so a failure before it still stands; an unfinished run has no conclusion and will decide
        && Suite(newer) != Suite(older)
        && newer.Str("name") == older.Str("name")
        && newer.Str("app", "slug") == older.Str("app", "slug");

    private static long Suite(JsonElement run) => run.At("check_suite")?.Long("id") ?? 0;
}
