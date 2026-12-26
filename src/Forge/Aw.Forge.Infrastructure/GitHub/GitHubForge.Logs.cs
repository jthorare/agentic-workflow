using System.Text;
using System.Text.Json;
using Aw.Forge.Core;
using Aw.Forge.Core.Refs;
using Aw.Kernel;

namespace Aw.Forge.Infrastructure.GitHub;

internal sealed partial class GitHubForge
{
    public async ValueTask<Result<string>> CheckLog(ForgeRef pull, string check, CancellationToken cancellationToken)
    {
        if (_api.Guard(pull.Host) is { } refused)
        {
            return refused;
        }

        var state = await ReadPull(pull, cancellationToken).ConfigureAwait(false);
        if (state.IsError)
        {
            return state.Error;
        }

        var runs = await CheckRuns(pull, state.Value.At("head")?.Str("sha") ?? string.Empty, cancellationToken).ConfigureAwait(false);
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

        var run = named.Find(static r => r.Str("conclusion") is not ("" or "success" or "neutral" or "skipped")) is { ValueKind: JsonValueKind.Object } failed ? failed : named[0];
        return await RunLog(pull, run, cancellationToken).ConfigureAwait(false);
    }

    // why: GitHub Actions leaves a check run's output empty; what explains a failed job is the job's log, and a job's id is its check run's id
    private async ValueTask<Result<string>> RunLog(ForgeRef pull, JsonElement run, CancellationToken cancellationToken)
    {
        var actions = run.Str("app", "slug") == "github-actions";
        if (actions)
        {
            var reply = await _api.CallRaw(pull.Host, Inv.S($"{RepoPath(pull)}/actions/jobs/{run.Long("id")}/logs"), cancellationToken).ConfigureAwait(false);
            if (reply.IsError)
            {
                return reply.Error;
            }

            if (reply.Value is { Ok: true, Raw: { Length: > 0 } bytes })
            {
                return Excerpt(UpToLastError(Encoding.UTF8.GetString(bytes)));
            }

            if (!reply.Value.Ok && reply.Value.Status is not (404 or 410))
            {
                return GitHubApi.Fail(reply.Value);
            }
        }

        var text = string.Join('\n', new[] { run.Str("output", "title"), run.Str("output", "summary"), run.Str("output", "text") }.Where(s => s.Length > 0));
        return actions && text.Length == 0 ? ForgeErrors.NotFound.With($"the log of '{run.Str("name")}' is gone") : Excerpt(text);
    }

    // why: after the step that failed, the job goes on to clean up, and that would be all a tail holds
    private static string UpToLastError(string log)
    {
        var last = log.LastIndexOf("##[error]", StringComparison.Ordinal);
        var end = last < 0 ? -1 : log.IndexOf('\n', last);
        return end < 0 ? log : log[..end].TrimEnd('\r');
    }

    private string Excerpt(string text)
    {
        var tail = text.Length > ForgeLimits.LogExcerptCharacters ? text[^ForgeLimits.LogExcerptCharacters..] : text;
        return redactor.Scrub(tail).Text;
    }
}
