namespace Aw.Sindri.Core.FixProofs;

/// <summary>One run of the check against one address.</summary>
/// <param name="Answer">What it says.</param>
/// <param name="Reason">Why, when it isn't a pass.</param>
/// <param name="Picture">A PNG of the page at the step that decided, or null.</param>
public sealed record ProofCheckRun(ProofAnswer Answer, string? Reason, ReadOnlyMemory<byte>? Picture);
