using Aw.BugFix.Core.Model;

namespace Aw.BugFix.Core.Rules;

/// <summary>What the orchestrator should do next, from the state alone (resume's answer).</summary>
public static class NextStep
{
    /// <summary>The next action.</summary>
    /// <param name="state">The bug fix.</param>
    /// <returns>One instruction line.</returns>
    public static string For(BugFixState state)
    {
        if (state.Finished)
        {
            return $"done ({Names.Of(state.Status)}); write resolution.md if not written";
        }

        // A resolving candidate wins over an escalation of another one in the same attempt.
        if (state.Phase == Phase.Evaluate && Final(state.CurrentCandidates) is { } final)
        {
            return ReportOf(final);
        }

        return state.Phase switch
        {
            Phase.Intake => "run /rootCause --investigate-only, then advance investigate --evidence <handoff.md>",
            Phase.Investigate => "build the check (ui-evidence script or regression test), run it on the unfixed code, then advance reproduce",
            Phase.Reproduce => state.Confirmed ? "start-attempt --mode A or C" : "start-attempt --mode B (no hypothesis is confirmed: competing implementers, one per open hypothesis)",
            Phase.Fix or Phase.Evaluate => InAttempt(state),
            Phase.Report => "done",
            _ => throw new ArgumentOutOfRangeException(nameof(state), state.Phase, "not a phase"),
        };
    }

    // the candidate that ends the fix: one that resolves the ticket, else one whose unproven part no attempt can prove
    private static Candidate? Final(IEnumerable<Candidate> current) =>
        current.FirstOrDefault(static c => c.Resolves) ?? current.FirstOrDefault(static c => c.EndsAttempts);

    private static string ReportOf(Candidate candidate) => $"advance report --candidate {candidate.Id.Value} --sweep <sweep.md>";

    // Phase 5 runs in the main checkout detached at the candidate, possibly left that way by an interrupted session,
    // so the step always names the exact commit.
    private static string InAttempt(BugFixState state)
    {
        var current = state.CurrentCandidates.ToList();
        if (Final(current) is { } final)
        {
            return ReportOf(final);
        }

        if (current.Find(static c => c.Run is null) is { } unrun)
        {
            return $"detach the main checkout at {unrun.Commit} ({unrun.Id.Value}), run the same check, then record-run {unrun.Id.Value}";
        }

        if (Interrupted(current) is { } interrupted)
        {
            return interrupted;
        }

        if (current.Find(static c => !c.Evaluated) is { } unjudged)
        {
            var again = unjudged.JudgeEscalations > 0 ? " again (judge escalated once; one more ask, then it falls back to unresolved)" : string.Empty;
            return $"judge {unjudged.Id.Value}{again} (if judge is unavailable, exit 3: retry with backoff, up to 3 tries, then advance report --unresolved)";
        }

        if (current.Count == 0)
        {
            return "dispatch the implementer(s), then record-candidate";
        }

        if (current.Count < AttemptRule.Candidates(state.Mode))
        {
            return "record-candidate for the second open hypothesis (mode B runs two competing candidates); if its implementer produced no usable commit, "
                + Onward(state, current);
        }

        return Onward(state, current);
    }

    // The reasons judge gave for the attempt's candidates go with the instruction, so the next attempt starts from them.
    private static string Onward(BugFixState state, List<Candidate> current)
    {
        if (!AttemptRule.CanStart(state, FixMode.A).IsSuccess)
        {
            return current.Find(static c => c.IsPartialFix) is { } partial ? ReportOf(partial) : "advance report --unresolved";
        }

        var reasons = current.SelectMany(static c => c.Verdict?.Reasons ?? []).Where(static r => !string.IsNullOrWhiteSpace(r)).ToList();
        return reasons.Count == 0 ? "start-attempt with the failure reasons" : $"start-attempt with the failure reasons (judge: {string.Join("; ", reasons)})";
    }

    // A question judge was asked whose answer was never recorded: asked once more, then left behind once no judge process is running.
    private static string? Interrupted(List<Candidate> current) =>
        current.Find(static c => c.JudgeInterrupted) is { } asked && current.TrueForAll(static c => c.Evaluated || c.JudgeInterrupted)
            ? asked.JudgeAsks < Candidate.MaxJudgeAsks
                ? $"judge {asked.Id.Value} again (its first call was interrupted and left no answer; one retry is allowed)"
                : $"judge was asked about {asked.Id.Value} {Candidate.MaxJudgeAsks} times without a recorded answer; if no judge process is still running (see judge why), start-attempt --mode <A|B|C> --abandon-judge, otherwise wait for it, or advance report --unresolved"
            : null;
}
