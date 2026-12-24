using System.Text.Json;
using Aw.Forge.Core.Pulls;
using Aw.Kernel;

namespace Aw.Forge.Infrastructure.GitHub;

/// <summary>The target: the pull request and its base branch, read before the lists and again after them.</summary>
internal sealed partial class GitHubObservation
{
    private string PullPath => Inv.S($"{_repoPath}/pulls/{pull.Number}");

    private string BranchPath(string branch) => _repoPath + "/branches/" + string.Join('/', branch.Split('/').Select(Uri.EscapeDataString));

    private async ValueTask<Result<(ObservedTarget? Target, JsonElement Branch)>> Target(CancellationToken cancellationToken)
    {
        var read = await GetPull(cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        if (read.Value is not { } json)
        {
            return (null, default);
        }

        var baseRef = (json.At("base") ?? default).Str("ref");
        var branch = await Get("target", BranchPath(baseRef), cancellationToken).ConfigureAwait(false);
        if (branch.IsError)
        {
            return branch.Error;
        }

        return (ObservationParts.Pinned(json, pull, Tip(branch.Value)), branch.Value ?? default);
    }

    private string Tip(JsonElement? branch)
    {
        var tip = branch?.At("commit")?.Str("sha") ?? string.Empty;
        if (branch is not null && tip.Length == 0)
        {
            Add(ObservationGapKind.MalformedList, "target", "the base branch answer had no tip commit");
        }

        return tip;
    }

    // A 404 on the pull request itself means there is nothing to observe: that one is an error, not a gap.
    private async ValueTask<Result<JsonElement?>> GetPull(CancellationToken cancellationToken)
    {
        var sent = await api.StrictGet(pull.Host, GitHubApi.Rest(pull.Host, PullPath), cancellationToken).ConfigureAwait(false);
        if (sent.IsSuccess && sent.Value.Status == 404)
        {
            return GitHubApi.Fail(sent.Value);
        }

        var json = Body("target", sent);
        if (json.IsSuccess && json.Value is { } body && (body.At("base")?.At("repo")?.Long("id") is not > 0 || body.At("head")?.Str("sha") is not { Length: > 0 }))
        {
            Add(ObservationGapKind.MalformedList, "target", "the pull request answer had no repository id or head");
        }

        return json;
    }

    private async ValueTask<string?> MergeBase(ObservedTarget target, CancellationToken cancellationToken)
    {
        if (target.BaseTip.Length == 0 || target.Head.Length == 0)
        {
            return null;
        }

        var reply = await Get("merge-base", $"{_repoPath}/compare/{target.BaseTip}...{target.Head}?per_page=1", cancellationToken).ConfigureAwait(false);
        var sha = reply.IsSuccess ? reply.Value?.At("merge_base_commit")?.Str("sha") : null;
        if (reply.IsSuccess && reply.Value is not null && string.IsNullOrEmpty(sha))
        {
            Add(ObservationGapKind.HeadProvenanceMissing, "merge-base", "the compare answer had no merge base");
        }

        return string.IsNullOrEmpty(sha) ? null : sha;
    }

    private async ValueTask Recheck(ObservedTarget target, CancellationToken cancellationToken)
    {
        var again = await Get("target", PullPath, cancellationToken).ConfigureAwait(false);
        Moved("head", target.Head, again.IsSuccess ? again.Value?.At("head")?.Str("sha") : null);
        var branch = await Get("target", BranchPath(target.BaseRef), cancellationToken).ConfigureAwait(false);
        Moved("base tip", target.BaseTip, branch.IsSuccess ? branch.Value?.At("commit")?.Str("sha") : null);
    }

    private void Moved(string what, string before, string? after)
    {
        if (_stopped)
        {
            return;
        }

        if (string.IsNullOrEmpty(after))
        {
            Add(ObservationGapKind.TargetMoved, "target", $"the {what} could not be read again, so the reading can't show it held still");
        }
        else if (!string.Equals(after, before, StringComparison.Ordinal))
        {
            Add(ObservationGapKind.TargetMoved, "target", $"the {what} moved from {before} to {after} during the reading");
        }
    }
}
