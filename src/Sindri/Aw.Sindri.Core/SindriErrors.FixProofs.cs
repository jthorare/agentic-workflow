using Aw.Kernel;

namespace Aw.Sindri.Core;

public static partial class SindriErrors
{
    /// <summary>SND-PROOF-001: the card has no check, or the one handed in can't be one.</summary>
    public static readonly ErrorDefinition ProofCheckInvalid = new("SND-PROOF-001", ErrorKind.Invalid, "This is not a check that can prove a repair");

    /// <summary>SND-PROOF-002: there are no two commits to compare.</summary>
    public static readonly ErrorDefinition ProofCommitsMissing = new("SND-PROOF-002", ErrorKind.Conflict, "There are no two commits to compare");

    /// <summary>SND-PROOF-003: Sindri can't start apps on this computer.</summary>
    public static readonly ErrorDefinition ProofAppsMissing = new("SND-PROOF-003", ErrorKind.Unavailable, "Sindri can't start this repo's app yet");

    /// <summary>SND-PROOF-004: the app of one commit did not come up.</summary>
    public static readonly ErrorDefinition ProofAppFailed = new("SND-PROOF-004", ErrorKind.Unavailable, "The app did not start");

    /// <summary>SND-PROOF-005: the checks and proofs can't be read or written.</summary>
    public static readonly ErrorDefinition ProofStoreUnusable = new("SND-PROOF-005", ErrorKind.Unavailable, "The checks and proofs can't be read or written");

    /// <summary>SND-PROOF-006: the card has no such check, proof or picture.</summary>
    public static readonly ErrorDefinition ProofNotFound = new("SND-PROOF-006", ErrorKind.NotFound, "The card has none");

    /// <summary>The supplied proof is for a different head or pack.</summary>
    public static readonly ErrorDefinition ProofHeadMismatch = new("SND-PROOF-007", ErrorKind.Conflict,
        "HEAD SHA or pack digest mismatch (fix: re-run proof on live PR HEAD)");

    /// <summary>The supplied evidence lacks an objective comparison.</summary>
    public static readonly ErrorDefinition ProofOutcomeMissing = new("SND-PROOF-008", ErrorKind.Invalid,
        "Missing proof outcome (fix: emit at least one objective before->after or invariant ProofOutcome)");

    /// <summary>SND-PROOF-009: the proof ran and the change failed it (exit 2, a value that got worse, or a pack that says FAIL).</summary>
    public static readonly ErrorDefinition ProofCommandFailed = new("SND-PROOF-009", ErrorKind.Conflict, "The change failed its proof");

    /// <summary>SND-PROOF-010: the board names no proof command, or its repository is not one of the profile's.</summary>
    public static readonly ErrorDefinition ProofCommandMissing = new("SND-PROOF-010", ErrorKind.Conflict, "The board has no proof command that can run");

    /// <summary>SND-PROOF-011: the proof command itself is broken, so the change was not judged.</summary>
    public static readonly ErrorDefinition ProofToolError = new("SND-PROOF-011", ErrorKind.Unavailable,
        "The proof command is broken, so the change was not judged (fix: repair the command or this computer, then run the proof again)");

    /// <summary>SND-PROOF-012: the proof passed and is not what the card asks for.</summary>
    public static readonly ErrorDefinition ProofPolicyUnsatisfied = new("SND-PROOF-012", ErrorKind.Conflict, "The proof is not what this card asks for");

    /// <summary>SND-PROOF-013: the picture can't become the one to compare with.</summary>
    public static readonly ErrorDefinition ProofBaselineNotEligible = new("SND-PROOF-013", ErrorKind.Conflict, "This picture can't be accepted");

    private static ErrorDefinition[] EveryFixProof() =>
        [ProofCheckInvalid, ProofCommitsMissing, ProofAppsMissing, ProofAppFailed,
            ProofStoreUnusable, ProofNotFound, ProofHeadMismatch, ProofOutcomeMissing, ProofCommandFailed, ProofCommandMissing, ProofToolError,
            ProofPolicyUnsatisfied, ProofBaselineNotEligible];
}
