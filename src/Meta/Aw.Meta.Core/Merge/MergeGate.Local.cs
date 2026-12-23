using System.Globalization;
using Aw.Meta.Core.Gate;

namespace Aw.Meta.Core.Merge;

// gate.localFallback.
public static partial class MergeGate
{
    private static readonly string[] _openStates = ["CLEAN", "UNSTABLE", "BLOCKED", "HAS_HOOKS"];

    // The local run stands in for CI, so it is held to the exact head and base: no docs-only carry and no equal-tree rule. GitHub's merge state is not
    // CLEAN while checks are open, so the open states pass; a conflict, a branch behind its base or an unread state still refuse.
    private static MergeCheck[] LocalCiChecks(MergeFacts facts, string reason)
    {
        var rest = facts.Review is null ? [Order(facts), Draft(facts)] : ReviewChecks(facts, facts.Review);
        var pr = facts.Pr.ToString(CultureInfo.InvariantCulture);
        if (facts.Gate is not { } gate || gate.Steps.Count == 0)
        {
            var lacking = facts.Gate is null ? string.Empty : "the local gate ran no step (no scope matched the diff); ";
            return [new MergeCheck("gate", Ok: false, $"CI has no finished verdict ({reason}); {lacking}run aw-meta gate-run {pr} --local"), .. rest];
        }

        var result = GateResult(gate, facts.FailingTests, facts.FailureCounts);
        var flakes = gate.Steps.SelectMany(step => step.Reruns).Where(rerun => rerun.Verdict == FlakeVerdict.Flake).Select(rerun => rerun.Test).ToList();
        return
        [
            new MergeCheck("gate", Ok: true, $"local gate run {gate.Run.ToString(CultureInfo.InvariantCulture)} at {gate.Head}; CI has no finished verdict ({reason})"),
            flakes.Count == 0 ? result : result with { Detail = result.Detail + " (" + string.Join(", ", flakes) + ")" },
            Scopes(gate, facts.PlannedScopes, facts.ScopeRuns),
            gate.Head == facts.CurrentHead
                ? new MergeCheck("head", Ok: true, "head unchanged since the local gate")
                : new MergeCheck("head", Ok: false, $"head moved from {gate.Head} to {facts.CurrentHead} since the local gate; run aw-meta gate-run {pr} --local"),
            gate.Stack.Count == 0 && gate.Main == facts.CurrentMain
                ? new MergeCheck("main", Ok: true, $"gate ran on main {gate.Main}")
                : new MergeCheck("main", Ok: false, $"main moved from {gate.Main} to {facts.CurrentMain} since the local gate; run aw-meta gate-run {pr} --local"),
            Base(facts),
            .. LocalLive(facts),
            .. rest,
        ];
    }

    // gate-run merges the head onto origin/main, so it proves nothing about another base branch.
    private static MergeCheck Base(MergeFacts facts) =>
        string.Equals(facts.LiveBase, "main", StringComparison.Ordinal)
            ? new MergeCheck("base", Ok: true, "targets main")
            : new MergeCheck("base", Ok: false, $"the pull request targets {facts.LiveBase ?? "an unread branch"}, and a local gate only merges onto main");

    private static MergeCheck[] LocalLive(MergeFacts facts)
    {
        if (facts.LiveError is not null || facts.LiveMergeState is not { } state || facts.LiveReviewDecision is not { } decision)
        {
            var why = $"could not read the live state from GitHub: {facts.LiveError ?? "no answer"}";
            return [new MergeCheck("merge-state", Ok: false, why), new MergeCheck("review-decision", Ok: false, why)];
        }

        return
        [
            _openStates.Contains(state, StringComparer.Ordinal)
                ? new MergeCheck("merge-state", Ok: true, state + " now")
                : new MergeCheck("merge-state", Ok: false, $"GitHub's merge state is {(state.Length == 0 ? "unknown" : state)} now"),
            ReviewNow(facts.RequireApproval, decision, CiGate.Review(decision, facts.LiveChangesRequested, facts.RequireApproval)),
        ];
    }
}
