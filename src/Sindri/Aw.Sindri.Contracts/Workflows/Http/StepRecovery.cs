namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>
/// What a step shows while Sindri brings it back after it lost the step's session (teams seam 4, issue 6025): the 'recovery' field of a node run and of a card's run summary.
/// Nothing recovers yet, so nothing sets it: a step without a recovery has no 'recovery' field.
/// </summary>
/// <param name="State">Where the recovery is.</param>
/// <param name="Try">The tries so far: 0, 1 or 2.</param>
/// <param name="Tries">The tries Sindri makes before the step turns red: 2.</param>
/// <param name="Conversation">Whether the new agent has the old conversation, or null while that is not known.</param>
/// <param name="Since">When Sindri lost the session.</param>
/// <param name="NextAt">When the next try starts, or null.</param>
/// <param name="Reason">One line in plain words.</param>
/// <param name="Check">What the owner has to look at, for <c>StepRecoveryState.NeedsCheck</c>; null otherwise.</param>
public sealed record StepRecovery(
    StepRecoveryState State,
    int Try,
    int Tries,
    StepRecoveryConversation? Conversation,
    DateTimeOffset Since,
    DateTimeOffset? NextAt,
    string Reason,
    StepRecoveryCheck? Check);
