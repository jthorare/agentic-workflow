using System.Globalization;

namespace Aw.Sindri.Core.FixProofs;

/// <summary>The rule that turns the runs on two commits into one verdict (issue 7049). Only Sindri applies it: no route takes a verdict.</summary>
public static class ProofRules
{
    /// <summary>How often the check runs on each commit.</summary>
    public const int RunsPerSide = 3;

    /// <summary>The verdict of <paramref name="runs"/>.</summary>
    /// <param name="runs">The runs on both commits.</param>
    /// <returns>The verdict and what it rests on.</returns>
    public static ProofFinding Decide(IReadOnlyList<ProofRun> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);

        // why first: a run that says nothing is no fail and no pass, so no count of the others can stand on it
        if (runs.FirstOrDefault(static r => r.Answer is not (ProofAnswer.Passed or ProofAnswer.Failed)) is { } silent)
        {
            return new ProofFinding(ProofVerdict.CantTell, string.Create(CultureInfo.InvariantCulture, $"Run {silent.Number} on the {Name(silent.Side)} commit says nothing: {silent.Reason ?? "no reason given"}"));
        }

        var before = Failed(runs, ProofSide.Old);
        var after = Failed(runs, ProofSide.New);
        return runs.Count != 2 * RunsPerSide || before is null || after is null
            ? new ProofFinding(ProofVerdict.CantTell, string.Create(CultureInfo.InvariantCulture, $"The check needs {RunsPerSide} runs on each commit"))
            : Of(before.Value, after.Value);
    }

    /// <summary>What one run says, from its steps.</summary>
    /// <param name="steps">Every step, in the order it ran.</param>
    /// <returns>The answer, and the reason when it isn't a pass.</returns>
    public static (ProofAnswer Answer, string? Reason) Read(IReadOnlyList<ProofStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        if (steps.Count == 0)
        {
            return (ProofAnswer.Unknown, "the run has no steps");
        }

        // why before the statuses: on an error page a step can miss, and hold, for a reason that has nothing to do with the fault
        if (steps.FirstOrDefault(static s => s.PageProblem is not null) is { } lost)
        {
            return (ProofAnswer.Unknown, Place(lost) + ": " + lost.PageProblem);
        }

        // why only the first: ui-evidence makes every step whatever an earlier one did, so what follows a miss is its consequence
        var misses = steps.GroupBy(static s => s.Viewport, StringComparer.Ordinal).Select(static g => g.FirstOrDefault(static s => !Is(s.Status, "passed"))).OfType<ProofStep>().Select(Miss).ToList();
        return misses.Count == 0 ? (ProofAnswer.Passed, null)
            : misses.Find(static m => m.Answer == ProofAnswer.Unknown) is { Reason: not null } silent ? silent
            : misses[0];
    }

    private static (ProofAnswer Answer, string? Reason) Miss(ProofStep step)
    {
        var place = Place(step);
        return !Is(step.Status, "failed") ? (ProofAnswer.Unknown, place + " could not be made")
            : Is(step.Action, "goto") ? (ProofAnswer.Unknown, place + " did not find its page")
            : (ProofAnswer.Failed, place + " did not show what the check expects");
    }

    private static string Place(ProofStep step) => string.Create(CultureInfo.InvariantCulture, $"step {step.Index} ({step.Action}, {step.Viewport})");

    private static ProofFinding Of(int before, int after) => (before, after) switch
    {
        ( > 0 and < RunsPerSide, _) => Mixed(ProofSide.Old, before),
        (_, > 0 and < RunsPerSide) => Mixed(ProofSide.New, after),
        (0, _) => new ProofFinding(ProofVerdict.NeverFailed, "The check passes on the old commit, so it doesn't show the fault"),
        (_, 0) => new ProofFinding(ProofVerdict.Fixed, string.Create(CultureInfo.InvariantCulture, $"The check fails {RunsPerSide} of {RunsPerSide} times on the old commit and passes {RunsPerSide} of {RunsPerSide} times on the new one")),
        _ => new ProofFinding(ProofVerdict.StillThere, "The check fails on both commits"),
    };

    private static ProofFinding Mixed(ProofSide side, int failed) =>
        new(ProofVerdict.ComesAndGoes, string.Create(CultureInfo.InvariantCulture, $"The check fails {failed} of {RunsPerSide} times on the {Name(side)} commit"));

    // how many runs failed; null when there are not exactly the runs the rule asks for
    private static int? Failed(IReadOnlyList<ProofRun> runs, ProofSide side)
    {
        var own = runs.Where(r => r.Side == side).ToList();
        return own.Count == RunsPerSide && own.TrueForAll(static r => r.Number is >= 1 and <= RunsPerSide) && own.Select(static r => r.Number).ToHashSet().Count == RunsPerSide ? own.Count(static r => r.Answer == ProofAnswer.Failed) : null;
    }

    private static string Name(ProofSide side) => side == ProofSide.Old ? "old" : "new";

    private static bool Is(string word, string expected) => string.Equals(word, expected, StringComparison.Ordinal);
}
