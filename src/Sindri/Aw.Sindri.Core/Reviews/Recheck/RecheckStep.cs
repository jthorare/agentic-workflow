namespace Aw.Sindri.Core.Reviews.Recheck;

/// <summary>The result of one fence step: the new slot, what happened and the token of a read to run next, if any.</summary>
/// <param name="Slot">The slot after the step.</param>
/// <param name="Outcome">What happened.</param>
/// <param name="Next">The token of the read now scheduled, or null when none is.</param>
public sealed record RecheckStep(RecheckSlot Slot, RecheckOutcome Outcome, RecheckFence? Next);
