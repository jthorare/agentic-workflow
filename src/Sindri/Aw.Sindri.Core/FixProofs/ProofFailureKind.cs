namespace Aw.Sindri.Core.FixProofs;

/// <summary>Why a card is not proven, as far as it says who has to act.</summary>
public enum ProofFailureKind
{
    /// <summary>The card is proven.</summary>
    None,

    /// <summary>The proof ran and the change failed it: the card's agent can fix that.</summary>
    AssertionFailed,

    /// <summary>The proof command or this computer is broken, so the change was not judged: no agent can fix that in its pull request.</summary>
    ToolError,

    /// <summary>There is no proof of this commit, for example because a newer one was pushed.</summary>
    MissingProof,
}
