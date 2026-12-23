using System.Globalization;
using Aw.Kernel;
using Aw.Redaction;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Forge;
using Aw.Sindri.Infrastructure.Workflow;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// For a skill Step with a 'pr' input (review, address-review): fetches the PR's head from origin into a branch of the run's own namespace, in the repo, before the session starts (skill flows spec §3.1). The session then reads the PR with
/// plain git, with no token and no network. A fetch that fails is the Step's failure, with git's words scrubbed, and no session starts.
/// </summary>
internal static class PrHeadFetch
{
    /// <summary>Fetches the PR head the request names.</summary>
    /// <param name="request">The launch.</param>
    /// <param name="cancellationToken">Cancels the fetch.</param>
    /// <returns>The branch and the sha it holds; null when the launch has no skill 'pr' input; SND-SKILL-006 or -008 when the input or the fetch is wrong.</returns>
    internal static async ValueTask<Result<FetchedPr?>> For(LaunchRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (StepEnvironment.PrBranchOf(request) is not { } branch || request.Skill?.Inputs.GetValueOrDefault(PrReference.InputKey) is not { } input)
        {
            return Results.Success<FetchedPr?>(value: null);
        }

        var number = PrReference.Number(input);
        if (number.IsError)
        {
            return number.Error;
        }

        // Number() already validated the input. A bare number has no link: it is scoped to this checkout.
        if (PrReference.PullLink(input) is { } qualified && !await MatchesOrigin(request.RepoPath, input, cancellationToken).ConfigureAwait(false))
        {
            return SindriErrors.SkillPrInputInvalid.With($"the PR is in {PrReference.OwnerRepoOf(qualified)}, which does not match this checkout's origin (fix: select the checkout for this PR and verify its origin)");
        }

        var head = await Fetched(request.RepoPath, number.Value, branch, cancellationToken).ConfigureAwait(false);
        if (head.IsError)
        {
            return head.Error;
        }

        var headBranch = PrReference.IsAllowedPushTarget(request.PrHeadBranch)
            ? request.PrHeadBranch
            : await UniqueRemoteBranchAt(request.RepoPath, head.Value, cancellationToken).ConfigureAwait(false);
        return new FetchedPr(branch, head.Value, headBranch);
    }

    // fetches the PR head into the branch and reads the commit it holds
    private static async ValueTask<Result<string>> Fetched(string repoPath, int number, string branch, CancellationToken cancellationToken)
    {
        var fetched = await GitProcess.Run(repoPath, ["fetch", "--quiet", "origin", PrReference.Refspec(number, branch)], cancellationToken).ConfigureAwait(false);
        if (fetched.Exit != 0)
        {
            return SindriErrors.SkillPrFetchFailed.With(FetchFailure(number, fetched));
        }

        var head = await GitProcess.Run(repoPath, ["rev-parse", "--verify", "refs/heads/" + branch], cancellationToken).ConfigureAwait(false);
        if (head.Exit != 0 || head.Output.Length == 0)
        {
            return SindriErrors.SkillPrFetchFailed.With($"git fetched the PR but {branch} can't be read: {Words(head)}");
        }

        return head.Output;
    }

    private static async ValueTask<bool> MatchesOrigin(string repoPath, string input, CancellationToken cancellationToken)
    {
        var origin = await GitProcess.Run(repoPath, ["remote", "get-url", "origin"], cancellationToken).ConfigureAwait(false);
        return origin.Exit == 0 && GitForgeRepos.Parse(origin.Output.Trim()) is { } repo
            && PrReference.PullLink(input, repo.Host, repo.Owner, repo.Name) is not null;
    }

    // Fallback when IPullRequests did not supply the PR's head branch: match the fetched PR head SHA against origin's heads,
    // returning a branch only when exactly one non-protected branch points at that commit (never guessing on ambiguity).
    private static async ValueTask<string?> UniqueRemoteBranchAt(string repoPath, string sha, CancellationToken cancellationToken)
    {
        var listed = await GitProcess.Run(repoPath, ["ls-remote", "--heads", "origin"], cancellationToken).ConfigureAwait(false);
        if (listed.Exit != 0 || listed.Output.Length == 0)
        {
            return null;
        }

        const string Prefix = "refs/heads/";
        string? match = null;
        foreach (var raw in listed.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var tab = raw.IndexOf('\t', StringComparison.Ordinal);
            if (tab <= 0)
            {
                continue;
            }

            var refSha = raw[..tab].Trim();
            var refName = raw[(tab + 1)..].Trim();
            if (!string.Equals(refSha, sha, StringComparison.OrdinalIgnoreCase) || !refName.StartsWith(Prefix, StringComparison.Ordinal))
            {
                continue;
            }

            var candidate = refName[Prefix.Length..];
            if (!PrReference.IsAllowedPushTarget(candidate))
            {
                continue;
            }

            if (match is not null)
            {
                return null;
            }

            match = candidate;
        }

        return match;
    }

    internal static string FetchFailure(int number, GitRun run)
    {
        var words = Words(run);
        return $"git fetch origin pull/{number.ToString(CultureInfo.InvariantCulture)}/head failed: {words} (fix: {FetchAdvice(words)})";
    }

    private static string FetchAdvice(string words)
    {
        if (words.Contains("couldn't find remote ref", StringComparison.OrdinalIgnoreCase)
            || words.Contains("remote ref does not exist", StringComparison.OrdinalIgnoreCase))
        {
            return "check that the PR exists on origin";
        }

        // A private repository can look missing when the caller lacks read permission.
        if (words.Contains("repository not found", StringComparison.OrdinalIgnoreCase))
        {
            return "check the repository path, credentials and read permission for origin";
        }

        if (words.Contains("authentication failed", StringComparison.OrdinalIgnoreCase)
            || words.Contains("permission denied", StringComparison.OrdinalIgnoreCase)
            || words.Contains("access denied", StringComparison.OrdinalIgnoreCase)
            || words.Contains("returned error: 401", StringComparison.OrdinalIgnoreCase)
            || words.Contains("returned error: 403", StringComparison.OrdinalIgnoreCase)
            || words.Contains("could not read Username", StringComparison.OrdinalIgnoreCase))
        {
            return "check credentials and read permission for origin";
        }

        return "check the Git error and whether origin is reachable";
    }

    private static string Words(GitRun run) =>
        Redactor.Default.Scrub(run.Error.Trim().Length > 0 ? run.Error.Trim() : "exit " + run.Exit.ToString(CultureInfo.InvariantCulture)).Text;
}
