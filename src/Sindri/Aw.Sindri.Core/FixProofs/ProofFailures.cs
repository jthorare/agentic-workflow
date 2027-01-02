namespace Aw.Sindri.Core.FixProofs;

/// <summary>Sorts the error codes of a proof by who has to act.</summary>
public static class ProofFailures
{
    /// <summary>The kind of one error.</summary>
    /// <param name="code">The error's code.</param>
    /// <returns>The kind; a proof code that says neither is a missing proof.</returns>
    public static ProofFailureKind Of(string code) =>
        Is(code, SindriErrors.ProofCommandFailed.Code) || Is(code, SindriErrors.ProofPolicyUnsatisfied.Code) ? ProofFailureKind.AssertionFailed
        : Is(code, SindriErrors.ProofToolError.Code) || Is(code, SindriErrors.ProofCommandMissing.Code) ? ProofFailureKind.ToolError
        : ProofFailureKind.MissingProof;

    /// <summary>The kind as a workflow reads it.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>'none', 'assertion_failed', 'tool_error' or 'missing_proof'.</returns>
    public static string Name(ProofFailureKind kind) => kind switch
    {
        ProofFailureKind.None => "none",
        ProofFailureKind.AssertionFailed => "assertion_failed",
        ProofFailureKind.ToolError => "tool_error",
        ProofFailureKind.MissingProof or _ => "missing_proof",
    };

    private static bool Is(string code, string other) => string.Equals(code, other, StringComparison.Ordinal);
}
