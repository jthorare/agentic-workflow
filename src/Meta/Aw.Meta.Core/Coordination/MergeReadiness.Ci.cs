using Aw.Kernel;
using Aw.Meta.Core.Config;
using Aw.Meta.Core.Gate;
using Aw.Meta.Core.Github;
using Aw.Meta.Core.Merge;

namespace Aw.Meta.Core.Coordination;

// gate.mode ci.
public sealed partial class MergeReadiness
{
    // gate.mode ci: the newest record is the read of the required checks; the merge state and review decision are read live. The scopes, main, merged-tree and test-log facts are not gathered.
    private async ValueTask<MergeAssessment> CiGated(TeamConfig team, int pr, IReadOnlyList<GateRecord> history, ReviewFacts? review, (PrDetails View, string Main) current)
    {
        var gate = history.FirstOrDefault(CiGate.IsCiRecord) ?? history[0];
        var (view, main) = current;
        var live = await repo.CiView(team.Repo, pr, reviews: !team.Gate.RequireApproval).ConfigureAwait(false);   // the gate-time record is not trusted for the merge state or the review
        if (team.Gate.LocalFallback && await NoVerdict(team, pr, view.Head).ConfigureAwait(false) is { } reason)
        {
            return await LocalStandIn(team, pr, review, current, (live, reason)).ConfigureAwait(false);
        }

        var facts = new MergeFacts
        {
            Pr = pr,
            Review = review,
            Gate = gate,
            CurrentHead = view.Head,
            CurrentMain = main,
            IsDraft = view.IsDraft,
            OpenPrs = await OpenBefore(team, pr).ConfigureAwait(false),
            MergeOrder = team.MergeOrder,
            CiGate = true,
            LiveMergeState = live.IsSuccess ? live.Value.MergeState : null,
            LiveReviewDecision = live.IsSuccess ? live.Value.ReviewDecision : null,
            LiveError = live.IsError ? live.Error.Message : null,
            RequireApproval = team.Gate.RequireApproval,
            LiveChangesRequested = live.IsSuccess ? live.Value.ChangesRequestedBy : null,
            LiveChecks = team.Gate.UsesAllChecks ? await ChecksNow(team.Repo, pr, view.Head, live).ConfigureAwait(false) : null,
        };
        return new MergeAssessment(team, [.. MergeGate.Evaluate(facts), State(view)], view);
    }

    // gate.checks "all": nothing on GitHub holds a merge for these checks, so they are read again. A head that differs between the two reads, or a failed read, refuses.
    private async ValueTask<IReadOnlyList<GateStep>> ChecksNow(string repoDirectory, int pr, string head, Result<PrCiState> live)
    {
        if (live.IsError || !string.Equals(live.Value.Head, head, StringComparison.Ordinal))
        {
            return [new GateStep(CiGate.ChecksStep, GateVerdict.Fail, live.IsError ? "not read: " + live.Error.Message : $"the head moved from {head} to {live.Value.Head} during the read")];
        }

        var checks = await repo.AllChecks(repoDirectory, pr, head).ConfigureAwait(false);
        return checks.IsError ? [new GateStep(CiGate.ChecksStep, GateVerdict.Fail, "could not read them: " + checks.Error.Message)] : CiGate.CheckSteps(checks.Value, all: true);
    }
}
