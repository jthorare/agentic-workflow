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
        var found = await _api.Fresh.All(query.Repo.Host, $"/repos/{query.Repo.Owner}/{query.Repo.Name}/pulls?state=open&head={head}", cancellationToken).ConfigureAwait(false);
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

    public async ValueTask<Result<IReadOnlyList<OpenHead>>> ListOpenHeads(ForgeRepo repo, CancellationToken cancellationToken)
    {
        if (_api.Guard(repo.Host) is { } refused)
        {
            return refused;
        }

        var found = await _api.All(repo.Host, $"/repos/{repo.Owner}/{repo.Name}/pulls?state=open&per_page=100", cancellationToken).ConfigureAwait(false);
        return found.IsError ? found.Error : Results.Success<IReadOnlyList<OpenHead>>([.. found.Value.Select(pull => Head(repo, pull))]);
    }

    private static OpenHead Head(ForgeRepo repo, JsonElement pull)
    {
        var head = pull.At("head") ?? default;
        var number = (int)pull.Long("number");
        return new OpenHead(new ForgeRef(ForgeKind.GitHub, repo.Host, repo.Owner, repo.Name, number), head.Str("ref"), HeadRepoName(head), pull.Flag("draft"), pull.Time("created_at"));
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

        var runs = await CheckRuns(_api.Fresh, pull, sha, cancellationToken).ConfigureAwait(false);
        if (runs.IsError)
        {
            return runs.Error;
        }

        return await Rerun(pull, [.. runs.Value.Where(r => Summarise(sha, [AsRun(r, sha)]).State == ChecksState.Failing)], cancellationToken).ConfigureAwait(false);
    }

    // why: GitHub Actions runs again through its own run ('rerun-failed-jobs'); a check run's 'rerequest' only tells the app that made it. A second job of a
    // run that already runs again is refused, so one call covers every failed job of a run.
    private async ValueTask<Result<CheckRerun>> Rerun(ForgeRef pull, IReadOnlyList<JsonElement> failed, CancellationToken cancellationToken)
    {
        var rerun = 0;
        var left = new List<RefusedCheck>();
        GitHubReply? refused = null;
        foreach (var group in failed.GroupBy(r => RerunPath(pull, r), StringComparer.Ordinal))
        {
            var reply = await _api.Call(pull.Host, HttpMethod.Post, group.Key, body: null, cancellationToken).ConfigureAwait(false);
            if (reply.IsError)
            {
                return reply.Error;
            }

            rerun += reply.Value.Ok ? group.Count() : 0;
            if (!reply.Value.Ok)
            {
                refused = reply.Value;
                left.AddRange(group.Select(r => new RefusedCheck(r.Str("name"), reply.Value.Body.Str("message"))));
            }
        }

        // why: some checks taken is a success; none taken and a "no" says GitHub's own reason
        return rerun == 0 && refused is { } no ? GitHubApi.Fail(no) : new CheckRerun(rerun, left);
    }

    private static string RerunPath(ForgeRef pull, JsonElement run)
    {
        var url = run.Str("details_url");
        var from = url.IndexOf("/actions/runs/", StringComparison.Ordinal);
        if (string.Equals(run.Str("app", "slug"), "github-actions", StringComparison.Ordinal) && from >= 0)
        {
            var id = url[(from + "/actions/runs/".Length)..].Split('/')[0];
            if (long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            {
                return Inv.S($"{RepoPath(pull)}/actions/runs/{number}/rerun-failed-jobs");
            }
        }

        return Inv.S($"{RepoPath(pull)}/check-runs/{run.Long("id")}/rerequest");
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
