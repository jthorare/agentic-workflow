using Aw.Meta.Core.Config;
using Aw.Meta.Core.Gate;
using Aw.Meta.Core.Github;
using Aw.Meta.Core.Merge;

namespace Aw.Meta.Core.Coordination;

// gate.localFallback: the local gate run that stands in while CI has no verdict.
public sealed partial class MergeReadiness
{
    // Null when CI has a verdict, or when the checks can't be read: the CI gate then decides, and refuses what it can't read.
    private async ValueTask<string?> NoVerdict(TeamConfig team, int pr, string head)
    {
        var checks = await Judged(team, pr, head).ConfigureAwait(false);
        if (checks.IsError)
        {
            return null;
        }

        IReadOnlySet<long> notStarted = new HashSet<long>();
        if (checks.Value.Any(check => string.Equals(check.Bucket, "fail", StringComparison.OrdinalIgnoreCase)))
        {
            var refused = await repo.NotStarted(team.Repo, head).ConfigureAwait(false);
            notStarted = refused.IsError ? notStarted : refused.Value;
        }

        return CiStanding.NoVerdict(checks.Value, notStarted);
    }

    // The checks that count. With no required check reported, every check on the head is judged: none at all is no verdict,
    // and one that ran and failed still refuses.
    private async ValueTask<Kernel.Result<IReadOnlyList<RequiredCheck>>> Judged(TeamConfig team, int pr, string head)
    {
        if (!team.Gate.UsesAllChecks)
        {
            var required = await repo.RequiredChecks(team.Repo, pr).ConfigureAwait(false);
            if (required.IsError || required.Value.Count > 0)
            {
                return required;
            }
        }

        return await repo.AllChecks(team.Repo, pr, head).ConfigureAwait(false);
    }

    private async ValueTask<MergeAssessment> LocalStandIn(TeamConfig team, int pr, ReviewFacts? review, (PrDetails View, string Main) current, (Kernel.Result<PrCiState> Live, string Reason) ci)
    {
        var (view, main) = current;
        var history = await gates.History(pr, CancellationToken.None).ConfigureAwait(false);
        var local = history.IsError ? [] : history.Value.Where(run => !CiGate.IsCiRecord(run)).ToList();
        var facts = new MergeFacts
        {
            Pr = pr,
            Review = review,
            CurrentHead = ci.Live.IsSuccess ? ci.Live.Value.Head : view.Head,
            CurrentMain = main,
            IsDraft = view.IsDraft,
            OpenPrs = await OpenBefore(team, pr).ConfigureAwait(false),
            MergeOrder = team.MergeOrder,
            CiGate = true,
            LocalReason = ci.Reason,
            LiveBase = ci.Live.IsSuccess ? ci.Live.Value.Base : null,
            LiveMergeState = ci.Live.IsSuccess ? ci.Live.Value.MergeState : null,
            LiveReviewDecision = ci.Live.IsSuccess ? ci.Live.Value.ReviewDecision : null,
            LiveChangesRequested = ci.Live.IsSuccess ? ci.Live.Value.ChangesRequestedBy : null,
            LiveError = ci.Live.IsError ? ci.Live.Error.Message : null,
            RequireApproval = team.Gate.RequireApproval,
        };
        if (local.Count > 0)
        {
            var (gate, _, scopeRuns) = Choose(local, view.Head, team.Gate);
            var (names, counts) = await FailingTests(gate).ConfigureAwait(false);
            facts = facts with { Gate = gate, ScopeRuns = scopeRuns, FailingTests = names, FailureCounts = counts, PlannedScopes = await Planned(team, gate).ConfigureAwait(false) };
        }

        return new MergeAssessment(team, [.. MergeGate.Evaluate(facts), State(view)], view);
    }
}
