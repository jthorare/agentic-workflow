namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>Joins the frozen brief's requirements to their proof for one exact target (issue 5222, position 08). Pure.</summary>
public static class ProjectCoverage
{
    /// <summary>Computes the project proof.</summary>
    /// <param name="request">The exact target.</param>
    /// <param name="brief">The frozen brief.</param>
    /// <param name="entries">The proof entries.</param>
    /// <returns>One row per brief requirement, in the brief's order.</returns>
    public static ProjectProof Compute(ProjectProofRequest request, ProjectBrief brief, IReadOnlyList<ProofEntry> entries) =>
        throw new NotSupportedException();
}
