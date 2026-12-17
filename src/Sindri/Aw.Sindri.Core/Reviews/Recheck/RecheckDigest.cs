using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Core.Reviews.Recheck;

/// <summary>
/// The digest of one decision as people see it (issue 5222, PR 14): the canonical target, the sorted reasons, the proof
/// references and the verdict. Poll times and reading digests are left out, so re-reading an unchanged pull request gives the
/// same digest and emits nothing.
/// </summary>
public static class RecheckDigest
{
    /// <summary>The digest.</summary>
    /// <param name="decision">The readiness decision.</param>
    /// <param name="proof">The project proof the decision read, or null when it couldn't be read.</param>
    /// <returns>Lowercase hex sha256.</returns>
    public static string Of(ReadinessDecision decision, ProjectProof? proof) => throw new NotSupportedException("red: digest");
}
