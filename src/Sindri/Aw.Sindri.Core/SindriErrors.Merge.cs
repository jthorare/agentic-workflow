using Aw.Kernel;

namespace Aw.Sindri.Core;

public static partial class SindriErrors
{
    /// <summary>SND-MERGE-001: the permission is 'ask' and the call is not the owner's own press on Merge or drag to Done.</summary>
    public static readonly ErrorDefinition MergeNeedsOwner = new("SND-MERGE-001", ErrorKind.Conflict, "The owner must allow this merge");

    /// <summary>SND-MERGE-002: the head in the call is not the head of the pull request now.</summary>
    public static readonly ErrorDefinition MergeHeadMoved = new("SND-MERGE-002", ErrorKind.Conflict, "The pull request changed since you looked");

    /// <summary>SND-MERGE-003: the review readiness decision for this head is 'held'.</summary>
    public static readonly ErrorDefinition MergeReviewHeld = new("SND-MERGE-003", ErrorKind.Conflict, "The review holds this merge");

    /// <summary>SND-MERGE-004: the card has an open question.</summary>
    public static readonly ErrorDefinition MergeQuestionOpen = new("SND-MERGE-004", ErrorKind.Conflict, "The card has an open question");

    private static ErrorDefinition[] EveryMerge() => [MergeNeedsOwner, MergeHeadMoved, MergeReviewHeld, MergeQuestionOpen];
}
