using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Checks;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Pushes an agent step's branch and opens the card's draft pull request (issue 6266). Everything that decides where the push goes is Sindri's own: the local branch is the one the launch made for
/// the step (<see cref="StepBranches"/>), read from a checkout of the profile; the remote branch is 'sindri/&lt;card id&gt;'; the repository is the checkout's origin on a host the profile
/// allows. The push carries a lease and is never forced. Sindri's own push runs no git hook, so the secret scan of a Step's pre-push hook runs here first, in process, and a scan that can't run refuses.
/// A retry looks first: the pull request is found by its head branch and the card's marker, and a branch that already holds this commit is not pushed again.
/// </summary>
/// <param name="approved">The live profile: the checkouts and each repo's 'allowPush'.</param>
/// <param name="tips">Reads the step's branch.</param>
/// <param name="forgeRepos">Names the repository of a checkout.</param>
/// <param name="pulls">Pushes, finds and opens, with the credential the forge port holds.</param>
/// <param name="scan">The secret scan of the outgoing commits.</param>
/// <param name="scrubber">Redacts the title and the body before they leave.</param>
/// <param name="runs">Reads which run a run was started again from.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class DraftPullPublisher(IApprovedProfile approved, IBranchTips tips, IForgeRepos forgeRepos, IPullRequests pulls, IPushScan scan, ITextScrubber scrubber, IWorkflowRunStore runs) : IDraftPullPort
{
    private sealed record Outgoing(string Checkout, PullRepo Repo, string Remote, string Sha);

    /// <summary>The marker a card's pull request carries in its body, so a later run finds it.</summary>
    /// <param name="ask">The ask.</param>
    /// <returns>The marker.</returns>
    internal static string MarkerOf(DraftPullAsk ask) => "sindri-card:" + ask.Card.Value;

    public async ValueTask<Result<DraftPullMade>> Publish(DraftPullAsk ask, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ask);
        var source = await Source(ask, cancellationToken).ConfigureAwait(false);
        if (source.IsError)
        {
            return source.Error;
        }

        var found = await pulls.Find(new FindPull(source.Value.Repo, source.Value.Remote, MarkerOf(ask)), cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        return found.Value is { } open
            ? await Update(source.Value, open, cancellationToken).ConfigureAwait(false)
            : await Open(source.Value, ask, cancellationToken).ConfigureAwait(false);
    }

    // What goes out and where to, from the profile and the run alone.
    private async ValueTask<Result<Outgoing>> Source(DraftPullAsk ask, CancellationToken cancellationToken)
    {
        var remote = OpenDraftPrBlock.BranchOf(ask.Card);
        if (!ask.Card.Value.All(static c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
        {
            return Refused($"the card id '{ask.Card.Value}' can't be part of a branch name");
        }

        var latest = await approved.Latest(cancellationToken).ConfigureAwait(false);
        if (latest.IsError)
        {
            return latest.Error;
        }

        var holder = await Holder(latest.Value?.Profile, ask, cancellationToken).ConfigureAwait(false);
        if (holder.IsError)
        {
            return holder.Error;
        }

        var (repo, tip) = holder.Value;
        if (!AllowsPush(latest.Value?.Profile, repo.Name))
        {
            return Refused($"the profile doesn't allow a push for the repo '{repo.Name}' (fix: set sandbox.repos.{repo.Name}.allowPush: true)");
        }

        var forgeRepo = await forgeRepos.OfWorkspace(repo.Path, cancellationToken).ConfigureAwait(false);
        return forgeRepo.IsError ? forgeRepo.Error : new Outgoing(repo.Path, forgeRepo.Value, remote, tip);
    }

    // The one checkout of the profile that holds the step's branch, and the branch's commit. The agent's own report of a branch or a commit is never read.
    private async ValueTask<Result<(RepoEntry Repo, string Sha)>> Holder(SindriProfile? profile, DraftPullAsk ask, CancellationToken cancellationToken)
    {
        var branches = await StepBranches.Of(runs, ask, cancellationToken).ConfigureAwait(false);
        foreach (var branch in branches)
        {
            var holders = await Holders(profile, branch, cancellationToken).ConfigureAwait(false);
            if (holders.Count > 1)
            {
                return Refused($"{holders.Count} repos of the profile hold the branch {branch}, so Sindri can't tell which one to push");
            }

            if (holders.Count == 1)
            {
                return holders[0];
            }
        }

        return Refused($"no repo of the profile holds the branch {branches[0]}: '{ask.From.Value}' is not an agent step of this run, or it has not run");
    }

    private async ValueTask<List<(RepoEntry Repo, string Sha)>> Holders(SindriProfile? profile, string branch, CancellationToken cancellationToken)
    {
        var holders = new List<(RepoEntry Repo, string Sha)>();
        foreach (var repo in profile?.Repos ?? [])
        {
            if (await tips.Tip(repo.Path, branch, cancellationToken).ConfigureAwait(false) is { } sha)
            {
                holders.Add((repo, sha));
            }
        }

        return holders;
    }

    private static bool AllowsPush(SindriProfile? profile, string repo) =>
        profile?.Sandbox?.Repos?.TryGetValue(repo, out var settings) == true && settings.AllowPush == true;

    // The card has an open pull request: nothing to do at the same commit, a leased push when this commit contains its head, a refusal otherwise.
    private async ValueTask<Result<DraftPullMade>> Update(Outgoing source, OpenedPull open, CancellationToken cancellationToken)
    {
        var view = await pulls.Get(open.Link, cancellationToken).ConfigureAwait(false);
        if (view.IsError)
        {
            return view.Error;
        }

        var head = view.Value.HeadSha;
        if (string.Equals(head, source.Sha, StringComparison.OrdinalIgnoreCase))
        {
            return new DraftPullMade(open.Link, open.Number, source.Remote, source.Sha, DraftPullMade.Unchanged);
        }

        if (!await tips.Contains(source.Checkout, source.Sha, head, cancellationToken).ConfigureAwait(false))
        {
            return Refused($"the pull request's branch {source.Remote} holds a commit that the step's branch does not contain; Sindri never forces a push (fix: bring that commit into the step's branch, or close the pull request)");
        }

        var pushed = await Push(source, head, cancellationToken).ConfigureAwait(false);
        if (pushed.IsError)
        {
            return pushed.Error;
        }

        return pushed.Value == PullPushOutcome.Pushed
            ? new DraftPullMade(open.Link, open.Number, source.Remote, source.Sha, DraftPullMade.Updated)
            : Refused(Unpushed(source, pushed.Value));
    }

    // The card has no open pull request: push a branch that must not exist yet, or prove that it already holds this commit (a cut after the push), then open the draft.
    private async ValueTask<Result<DraftPullMade>> Open(Outgoing source, DraftPullAsk ask, CancellationToken cancellationToken)
    {
        var target = await pulls.DefaultBranch(source.Repo, cancellationToken).ConfigureAwait(false);
        if (target.IsError)
        {
            return target.Error;
        }

        // why before the push: the forge refuses a pull request without a commit, and the pushed branch would stay behind and block the card's next run
        if (await tips.OnRemoteBranch(source.Checkout, source.Sha, target.Value, cancellationToken).ConfigureAwait(false))
        {
            return Refused($"the step '{ask.From.Value}' made no commit: {target.Value} already holds the commit of its branch; nothing was pushed");
        }

        var pushed = await PushNew(source, cancellationToken).ConfigureAwait(false);
        if (pushed.IsError)
        {
            return pushed.Error;
        }

        if (pushed.Value != PullPushOutcome.Pushed)
        {
            return Refused(Unpushed(source, pushed.Value));
        }

        // why this order: the redaction reads the text as it was written, and the cut comes last, so no part of a secret is left at the end
        var title = OpenDraftPrBlock.Cut(OpenDraftPrBlock.OneLine(scrubber.Scrub(ask.Title)));
        // why Draft is a constant: this port has no way to open a pull request that is ready, to mark one ready or to merge one
        var opened = await pulls.Open(new OpenPull(source.Repo, source.Remote, target.Value, source.Sha, title, scrubber.Scrub(ask.Body), Draft: true, MarkerOf(ask)), cancellationToken).ConfigureAwait(false);
        return opened.IsError ? opened.Error : new DraftPullMade(opened.Value.Link, opened.Value.Number, source.Remote, source.Sha, DraftPullMade.Opened);
    }

    private async ValueTask<Result<PullPushOutcome>> PushNew(Outgoing source, CancellationToken cancellationToken)
    {
        var pushed = await Push(source, lease: null, cancellationToken).ConfigureAwait(false);
        // why: a push of the commit with a lease on that same commit changes nothing, and passes only when the remote branch holds exactly it
        return pushed is { IsSuccess: true, Value: PullPushOutcome.HeadMoved }
            ? await pulls.PushBranch(new PullBranchPush(source.Repo, source.Checkout, source.Remote, source.Sha, source.Sha), cancellationToken).ConfigureAwait(false)
            : pushed;
    }

    // The scan first: a finding, or a scan that can't run, sends nothing.
    private async ValueTask<Result<PullPushOutcome>> Push(Outgoing source, string? lease, CancellationToken cancellationToken)
    {
        var scanned = await scan.Outgoing(source.Checkout, source.Sha, lease, cancellationToken).ConfigureAwait(false);
        return scanned.IsError
            ? scanned.Error
            : await pulls.PushBranch(new PullBranchPush(source.Repo, source.Checkout, source.Remote, source.Sha, lease), cancellationToken).ConfigureAwait(false);
    }

    private static string Unpushed(Outgoing source, PullPushOutcome outcome) => outcome == PullPushOutcome.HeadMoved
        ? $"the remote branch {source.Remote} holds another commit and no open pull request of this card uses it; Sindri never forces a push (fix: delete that branch, or reopen its pull request)"
        : $"the remote turned the push to {source.Remote} away (a rule of the repository); nothing was opened";

    private static Error Refused(string why) => SindriErrors.GraphBlockFailed.With($"{OpenDraftPrBlock.TypeName}: {why}");
}
