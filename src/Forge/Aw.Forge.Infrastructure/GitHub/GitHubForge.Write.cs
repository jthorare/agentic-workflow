using System.Globalization;
using System.Text.Json;
using Aw.Forge.Core;
using Aw.Forge.Core.Pulls;
using Aw.Forge.Core.Refs;
using Aw.Kernel;

namespace Aw.Forge.Infrastructure.GitHub;

internal sealed partial class GitHubForge
{
    public async ValueTask<Result<ForgeRef?>> FindPull(FindPullQuery query, CancellationToken cancellationToken)
    {
        if (_api.Guard(query.Repo.Host) is { } refused)
        {
            return refused;
        }

        var head = Uri.EscapeDataString($"{query.Repo.Owner}:{query.Head}");
        var found = await _api.All(query.Repo.Host, $"/repos/{query.Repo.Owner}/{query.Repo.Name}/pulls?state=open&head={head}", cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        foreach (var pull in found.Value)
        {
            if ((query.Author is null || pull.Str("user", "login") == query.Author)
                && (query.Marker is null || ForgeMarker.IsIn(pull.Str("body"), query.Marker)))
            {
                return Results.Success<ForgeRef?>(new ForgeRef(ForgeKind.GitHub, query.Repo.Host, query.Repo.Owner, query.Repo.Name, (int)pull.Long("number")));
            }
        }

        return Results.Success<ForgeRef?>(value: null);
    }

    public async ValueTask<Result<ForgeRef>> OpenPull(OpenPullRequest request, CancellationToken cancellationToken)
    {
        if (_api.Guard(request.Repo.Host) is { } refused)
        {
            return refused;
        }

        var body = J.Object(w =>
        {
            w.WriteString("title", request.Title);
            w.WriteString("head", request.Head);
            w.WriteString("base", request.Base);
            w.WriteString("body", request.Body);
            w.WriteBoolean("draft", request.Draft);
        });
        var reply = await _api.Call(request.Repo.Host, HttpMethod.Post, $"/repos/{request.Repo.Owner}/{request.Repo.Name}/pulls", body, cancellationToken).ConfigureAwait(false);
        if (reply.IsError)
        {
            return reply.Error;
        }

        if (!reply.Value.Ok)
        {
            return GitHubApi.Fail(reply.Value);
        }

        var opened = new ForgeRef(ForgeKind.GitHub, request.Repo.Host, request.Repo.Owner, request.Repo.Name, (int)reply.Value.Body.Long("number"));
        if (request.Labels is { Count: > 0 } labels)
        {
            await ApplyLabels(opened, labels, cancellationToken).ConfigureAwait(false);
        }

        return opened;
    }

    // why: the pull request exists now, so a label that GitHub refuses (an unknown name without push access, a rate limit) must not fail the open and
    // make a retry open a second one. The adapter has no logger; the snapshot's Labels shows what landed.
    private async ValueTask ApplyLabels(ForgeRef pull, IReadOnlyList<string> labels, CancellationToken cancellationToken)
    {
        var body = J.Object(w =>
        {
            w.WriteStartArray("labels");
            foreach (var label in labels)
            {
                w.WriteStringValue(label);
            }

            w.WriteEndArray();
        });
        _ = await _api.Call(pull.Host, HttpMethod.Post, Inv.S($"{RepoPath(pull)}/issues/{pull.Number}/labels"), body, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<Result<Unit>> UpdatePull(UpdatePullRequest request, CancellationToken cancellationToken)
    {
        var body = J.Object(w =>
        {
            if (request.Title is not null)
            {
                w.WriteString("title", request.Title);
            }

            if (request.Body is not null)
            {
                w.WriteString("body", request.Body);
            }
        });
        return await Patch(request.Pull, body, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<Result<Unit>> Retarget(ForgeRef pull, string newBase, CancellationToken cancellationToken) =>
        await Patch(pull, J.Object(w => w.WriteString("base", newBase)), cancellationToken).ConfigureAwait(false);

    public async ValueTask<Result<MergeOutcome>> Merge(MergeRequest request, CancellationToken cancellationToken)
    {
        var pull = request.Pull;
        if (_api.Guard(pull.Host) is { } refused)
        {
            return refused;
        }

        var method = request.Method switch { MergeMethod.Squash => "squash", MergeMethod.Rebase => "rebase", MergeMethod.Merge => "merge", _ => "merge" };
        var body = J.Object(w =>
        {
            w.WriteString("sha", request.ExpectedHead);
            w.WriteString("merge_method", method);
        });
        var reply = await _api.Call(pull.Host, HttpMethod.Put, Inv.S($"{RepoPath(pull)}/pulls/{pull.Number}/merge"), body, cancellationToken).ConfigureAwait(false);
        if (reply.IsError)
        {
            return reply.Error;
        }

        return reply.Value.Status switch
        {
            >= 200 and < 300 => new MergeOutcome(MergeStatus.Merged, reply.Value.Body.Str("sha"), Reason: null),
            409 => new MergeOutcome(MergeStatus.HeadMoved, MergedSha: null, Reason: null),
            405 or 422 => new MergeOutcome(MergeStatus.Blocked, MergedSha: null, Reason: reply.Value.Body.Str("message")),
            _ => GitHubApi.Fail(reply.Value),
        };
    }

    public async ValueTask<Result<CheckRerun>> RerunChecks(ForgeRef pull, string sha, CancellationToken cancellationToken)
    {
        if (_api.Guard(pull.Host) is { } refused)
        {
            return refused;
        }

        var runs = await CheckRuns(pull, sha, cancellationToken).ConfigureAwait(false);
        if (runs.IsError)
        {
            return runs.Error;
        }

        var (asked, rerun, stillRunning, refusal) = (0, 0, false, default(string));
        var failed = runs.Value.Where(r => Summarise(sha, [AsRun(r, sha)]).State == ChecksState.Failing);
        foreach (var ask in failed.GroupBy(r => RerunPath(pull, r), StringComparer.Ordinal))
        {
            var reply = await _api.Call(pull.Host, HttpMethod.Post, ask.Key, body: null, cancellationToken).ConfigureAwait(false);
            if (reply.IsError)
            {
                return reply.Error;
            }

            asked += ask.Count();
            if (reply.Value.Ok)
            {
                rerun += ask.Count();
                continue;
            }

            refusal ??= reply.Value.Body.Str("message");
            stillRunning |= runs.Value.Any(r => r.Str("status") != "completed" && string.Equals(RerunPath(pull, r), ask.Key, StringComparison.Ordinal));
        }

        return new CheckRerun(asked, rerun, string.IsNullOrEmpty(refusal) ? null : refusal, stillRunning);
    }

    // why: GitHub gives check writes to GitHub Apps only and the login here is often a person's, so an Actions check runs again through its workflow run
    private static string RerunPath(ForgeRef pull, JsonElement check)
    {
        var url = check.Str("details_url").Split("/actions/runs/");
        return check.Str("app", "slug") == "github-actions" && url.Length == 2 && long.TryParse(url[1].Split('/')[0], NumberStyles.None, CultureInfo.InvariantCulture, out var run)
            ? Inv.S($"{RepoPath(pull)}/actions/runs/{run}/rerun-failed-jobs")
            : Inv.S($"{RepoPath(pull)}/check-runs/{check.Long("id")}/rerequest");
    }

    private async ValueTask<Result<Unit>> Patch(ForgeRef pull, byte[] body, CancellationToken cancellationToken)
    {
        if (_api.Guard(pull.Host) is { } refused)
        {
            return refused;
        }

        var reply = await _api.Call(pull.Host, HttpMethod.Patch, Inv.S($"{RepoPath(pull)}/pulls/{pull.Number}"), body, cancellationToken).ConfigureAwait(false);
        if (reply.IsError)
        {
            return reply.Error;
        }

        return reply.Value.Ok ? Results.Ok() : GitHubApi.Fail(reply.Value);
    }
}
