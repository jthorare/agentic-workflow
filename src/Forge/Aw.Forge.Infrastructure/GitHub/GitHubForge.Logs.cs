using System.Text.Json;
using Aw.Forge.Core;
using Aw.Forge.Core.Pulls;
using Aw.Forge.Core.Refs;
using Aw.Forge.Infrastructure.Logs;
using Aw.Kernel;

namespace Aw.Forge.Infrastructure.GitHub;

internal sealed partial class GitHubForge
{
    public async ValueTask<Result<CheckExcerpt>> CheckLog(ForgeRef pull, string check, CancellationToken cancellationToken)
    {
        if (_api.Guard(pull.Host) is { } refused)
        {
            return refused;
        }

        var state = await ReadPull(_api, pull, cancellationToken).ConfigureAwait(false);
        if (state.IsError)
        {
            return state.Error;
        }

        var runs = await CheckRuns(_api, pull, state.Value.At("head")?.Str("sha") ?? string.Empty, cancellationToken).ConfigureAwait(false);
        if (runs.IsError)
        {
            return runs.Error;
        }

        // why: two workflows may name a job alike; the log asked for is the failed one's
        var named = runs.Value.Where(r => r.Str("name") == check).ToList();
        if (named.Count == 0)
        {
            return ForgeErrors.NotFound.With($"no check named '{check}'");
        }

        var run = named.OrderBy(static r => r.Str("conclusion") switch { "failure" or "timed_out" or "action_required" => 0, "cancelled" => 1, _ => 2 }).First();
        return await RunLog(pull, run, cancellationToken).ConfigureAwait(false);
    }

    // why: GitHub Actions leaves a check run's output empty; what explains a failed job is the job's log, and a job's id is its check run's id
    private async ValueTask<Result<CheckExcerpt>> RunLog(ForgeRef pull, JsonElement run, CancellationToken cancellationToken)
    {
        var actions = run.Str("app", "slug") == "github-actions";
        if (actions)
        {
            CheckExcerpt? excerpt = null;
            var reply = await _api.CallStream(pull.Host, Inv.S($"{RepoPath(pull)}/actions/jobs/{run.Long("id")}/logs"), async (body, ct) => excerpt = await LogReader.Read(body, redactor, ct).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
            if (reply.IsError)
            {
                return reply.Error;
            }

            if (excerpt is { Lines.Length: > 0 })
            {
                return excerpt;
            }

            if (!reply.Value.Ok && reply.Value.Status is not (404 or 410))
            {
                return GitHubApi.Fail(reply.Value);
            }
        }

        var text = string.Join('\n', new[] { run.Str("output", "title"), run.Str("output", "summary"), run.Str("output", "text") }.Where(s => s.Length > 0));
        return actions && text.Length == 0 ? ForgeErrors.NotFound.With($"the log of '{run.Str("name")}' is gone") : LogReader.Of(text, redactor);
    }
}
