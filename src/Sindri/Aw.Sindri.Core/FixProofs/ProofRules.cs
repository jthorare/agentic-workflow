namespace Aw.Sindri.Core.FixProofs;

/// <summary>The rule that turns the runs on two commits into one verdict (issue 7049). Only Sindri applies it: no route takes a verdict.</summary>
public static class ProofRules
{
    /// <summary>How often the check runs on each commit.</summary>
    public const int RunsPerSide = 3;

    /// <summary>The verdict of <paramref name="runs"/>.</summary>
    /// <param name="runs">The runs on both commits.</param>
    /// <returns>The verdict and what it rests on.</returns>
    public static ProofFinding Decide(IReadOnlyList<ProofRun> runs) => throw new NotSupportedException();

    /// <summary>What one run says, from its steps.</summary>
    /// <param name="steps">Every step, in the order it ran.</param>
    /// <returns>The answer, and the reason when it isn't a pass.</returns>
    public static (ProofAnswer Answer, string? Reason) Read(IReadOnlyList<ProofStep> steps) => throw new NotSupportedException();
}
