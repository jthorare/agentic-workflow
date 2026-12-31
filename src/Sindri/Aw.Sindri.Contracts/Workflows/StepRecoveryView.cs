namespace Aw.Sindri.Contracts.Workflows;

/// <summary>The 'recovery' of a node run or a card's run summary (teams seam 4). The words are strings, so a state from a newer Sindri still reads.</summary>
/// <param name="State">'reconnecting', 'continuing', 'waiting-owner', 'needs-check' or 'failed'.</param>
/// <param name="Try">The tries so far.</param>
/// <param name="Tries">The tries before the step turns red.</param>
/// <param name="Since">When Sindri lost the session.</param>
/// <param name="Reason">One line in plain words.</param>
/// <param name="Conversation">'same', 'new', or null while not known.</param>
/// <param name="NextAt">When the next try starts, or null.</param>
/// <param name="Check">What the owner has to look at, for 'needs-check'; null otherwise.</param>
public sealed record StepRecoveryView(
    string State, int Try, int Tries, DateTimeOffset Since, string Reason, string? Conversation = null, DateTimeOffset? NextAt = null, StepRecoveryCheckView? Check = null);
